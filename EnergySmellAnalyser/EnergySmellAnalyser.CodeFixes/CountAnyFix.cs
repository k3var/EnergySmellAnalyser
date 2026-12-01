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

namespace EnergySmellAnalyser
{
    [ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(CountAnyFixProvider)), Shared]
    public class CountAnyFixProvider : CodeFixProvider
    {
        private const string Title = "Use Any()";

        public sealed override ImmutableArray<string> FixableDiagnosticIds
            => ImmutableArray.Create(CountAnyAnalyser.DiagnosticId);

        public sealed override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

        public sealed override async Task RegisterCodeFixesAsync(CodeFixContext context)
        {
            var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
            if (root == null) return;

            var diagnostic = context.Diagnostics.First();
            var binary = root.FindNode(diagnostic.Location.SourceSpan)
                .FirstAncestorOrSelf<BinaryExpressionSyntax>();
            if (binary == null) return;

            InvocationExpressionSyntax invocation;
            bool wantsAny;
            if (!CountAnyAnalyser.TryMatch(binary, out invocation, out wantsAny)) return;

            context.RegisterCodeFix(
                CodeAction.Create(Title, ct => ApplyFixAsync(context.Document, binary, ct), equivalenceKey: Title),
                diagnostic);
        }

        private static async Task<Document> ApplyFixAsync(
            Document document, BinaryExpressionSyntax binary, CancellationToken ct)
        {
            InvocationExpressionSyntax invocation;
            bool wantsAny;
            CountAnyAnalyser.TryMatch(binary, out invocation, out wantsAny);

            // x.Count(...)  ->  x.Any(...)   (keeps the receiver and any predicate)
            var member = (MemberAccessExpressionSyntax)invocation.Expression;
            var anyCall = invocation
                .WithExpression(member.WithName(SyntaxFactory.IdentifierName("Any")))
                .WithoutTrivia();

            // "== 0" means "has nothing", so it becomes !x.Any()
            ExpressionSyntax replacement = wantsAny
                ? (ExpressionSyntax)anyCall
                : SyntaxFactory.PrefixUnaryExpression(SyntaxKind.LogicalNotExpression, anyCall);
            replacement = replacement.WithTriviaFrom(binary);

            var root = await document.GetSyntaxRootAsync(ct).ConfigureAwait(false);
            return document.WithSyntaxRoot(root.ReplaceNode(binary, replacement));
        }
    }
}