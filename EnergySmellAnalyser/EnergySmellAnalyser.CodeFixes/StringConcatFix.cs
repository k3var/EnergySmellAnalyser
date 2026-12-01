using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Editing;
using Microsoft.CodeAnalysis.Formatting;

namespace EnergySmellAnalyser
{
    [ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(StringConcatFixProvider)), Shared]
    public class StringConcatFixProvider : CodeFixProvider
    {
        private const string Title = "Use StringBuilder";

        public sealed override ImmutableArray<string> FixableDiagnosticIds
            => ImmutableArray.Create(StringConcatLoopAnalyser.DiagnosticId);

        // The fix rewrites several statements at once, so "Fix all" isn't offered.
        public sealed override FixAllProvider GetFixAllProvider() => null;

        public sealed override async Task RegisterCodeFixesAsync(CodeFixContext context)
        {
            var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
            var model = await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
            if (root == null || model == null) return;

            var diagnostic = context.Diagnostics.First();
            var assignment = root.FindNode(diagnostic.Location.SourceSpan)
                .FirstAncestorOrSelf<AssignmentExpressionSyntax>();
            if (assignment == null) return;

            // Only offer the fix when it is safe (see FixPlan below)
            var plan = FixPlan.TryCreate(assignment, model, context.CancellationToken);
            if (plan == null) return;

            context.RegisterCodeFix(
                CodeAction.Create(Title, ct => ApplyFixAsync(context.Document, plan, ct), equivalenceKey: Title),
                diagnostic);
        }

        private static async Task<Document> ApplyFixAsync(Document document, FixPlan plan, CancellationToken ct)
        {
            var editor = await DocumentEditor.CreateAsync(document, ct).ConfigureAwait(false);
            var g = editor.Generator;

            // 1. Each "x += value;" becomes "xBuilder.Append(value);"
            foreach (var statement in plan.ConcatStatements)
            {
                var value = ((AssignmentExpressionSyntax)statement.Expression).Right.WithoutTrivia();
                var append = g.ExpressionStatement(
                        g.InvocationExpression(
                            g.MemberAccessExpression(g.IdentifierName(plan.BuilderName), "Append"),
                            value))
                    .WithTriviaFrom(statement);
                editor.ReplaceNode(statement, append);
            }

            // 2. Before the loop: var xBuilder = new System.Text.StringBuilder(x);
            var declaration = g.LocalDeclarationStatement(
                    plan.BuilderName,
                    g.ObjectCreationExpression(
                        g.DottedName("System.Text.StringBuilder"),
                        g.IdentifierName(plan.VariableName)))
                .WithAdditionalAnnotations(Formatter.Annotation);

            // 3. After the loop: x = xBuilder.ToString();
            var assignBack = g.ExpressionStatement(
                    g.AssignmentStatement(
                        g.IdentifierName(plan.VariableName),
                        g.InvocationExpression(
                            g.MemberAccessExpression(g.IdentifierName(plan.BuilderName), "ToString"))))
                .WithAdditionalAnnotations(Formatter.Annotation);

            editor.InsertBefore(plan.Loop, declaration);
            editor.InsertAfter(plan.Loop, assignBack);

            return editor.GetChangedDocument();
        }

        // Works out whether the fix is safe, and what needs changing.
        private sealed class FixPlan
        {
            private FixPlan(StatementSyntax loop, string variableName, string builderName,
                ImmutableArray<ExpressionStatementSyntax> concatStatements)
            {
                Loop = loop;
                VariableName = variableName;
                BuilderName = builderName;
                ConcatStatements = concatStatements;
            }

            public StatementSyntax Loop { get; }
            public string VariableName { get; }
            public string BuilderName { get; }
            public ImmutableArray<ExpressionStatementSyntax> ConcatStatements { get; }

            public static FixPlan TryCreate(
                AssignmentExpressionSyntax assignment, SemanticModel model, CancellationToken ct)
            {
                // Must be a plain local variable
                var target = assignment.Left as IdentifierNameSyntax;
                if (target == null) return null;
                var local = model.GetSymbolInfo(target, ct).Symbol as ILocalSymbol;
                if (local == null) return null;

                // The loop must sit directly in a { } block so we can add lines before and after it
                var loop = FindEnclosingLoop(assignment);
                if (loop == null || !(loop.Parent is BlockSyntax)) return null;

                // The variable must be declared before the loop, not in the loop's own header
                foreach (var reference in local.DeclaringSyntaxReferences)
                {
                    if (reference.SyntaxTree == loop.SyntaxTree && loop.Span.Contains(reference.Span))
                        return null;
                }

                // Don't clash with an existing name
                var builderName = local.Name + "Builder";
                if (!model.LookupSymbols(loop.SpanStart, name: builderName).IsEmpty) return null;

                // Every use of the variable inside the loop must be "x += something;"
                var statements = ImmutableArray.CreateBuilder<ExpressionStatementSyntax>();
                foreach (var name in loop.DescendantNodes().OfType<IdentifierNameSyntax>())
                {
                    if (name.Identifier.ValueText != local.Name) continue;
                    if (!SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(name, ct).Symbol, local))
                        continue;

                    var concat = name.Parent as AssignmentExpressionSyntax;
                    var statement = concat?.Parent as ExpressionStatementSyntax;
                    if (concat == null || statement == null
                        || !concat.IsKind(SyntaxKind.AddAssignmentExpression)
                        || concat.Left != name)
                        return null; // used another way, so a StringBuilder would change behaviour

                    statements.Add(statement);
                }

                if (statements.Count == 0) return null;
                return new FixPlan(loop, local.Name, builderName, statements.ToImmutable());
            }

            private static StatementSyntax FindEnclosingLoop(SyntaxNode node)
            {
                foreach (var ancestor in node.Ancestors())
                {
                    switch (ancestor)
                    {
                        case ForStatementSyntax _:
                        case CommonForEachStatementSyntax _:
                        case WhileStatementSyntax _:
                        case DoStatementSyntax _:
                            return (StatementSyntax)ancestor;

                        case BaseMethodDeclarationSyntax _:
                        case LocalFunctionStatementSyntax _:
                        case AnonymousFunctionExpressionSyntax _:
                            return null;
                    }
                }
                return null;
            }
        }
    }
}