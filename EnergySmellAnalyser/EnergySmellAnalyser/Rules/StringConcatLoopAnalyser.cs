using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace EnergySmellAnalyser
{
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
public class StringConcatLoopAnalyser : DiagnosticAnalyzer
    {
        public const string DiagnosticId = "ESA001";

        private static readonly DiagnosticDescriptor Rule = new DiagnosticDescriptor(
            DiagnosticId,
            "String concatenation in loop",
            "'{0}' builds a string inside a loop; consider StringBuilder",
            "Energy",
            DiagnosticSeverity.Warning,
            isEnabledByDefault: true);

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics
            => ImmutableArray.Create(Rule);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();

            // "Call AnalyzeAssignment every time Roslyn finds a += expression"
            context.RegisterSyntaxNodeAction(AnalyzeAssignment, SyntaxKind.AddAssignmentExpression);
        }

        private static void AnalyzeAssignment(SyntaxNodeAnalysisContext context)
        {
            var assignment = (AssignmentExpressionSyntax)context.Node;

            // Check 1: is the variable being added to a string?
            var type = context.SemanticModel
                .GetTypeInfo(assignment.Left, context.CancellationToken).Type;
            if (type == null || type.SpecialType != SpecialType.System_String)
                return;

            // Check 2: is this inside a loop?
            var loopBody = FindEnclosingLoopBody(assignment);
            if (loopBody == null)
                return;

            // Check 3: was the string created fresh inside the loop body?
            // If so it never keeps growing, so it isn't a problem.
            if (IsDeclaredInside(assignment.Left, loopBody, context))
                return;

            context.ReportDiagnostic(
                Diagnostic.Create(Rule, assignment.GetLocation(), assignment.Left.ToString()));
        }

        // Walks up from the += to find the nearest loop and returns its body.
        // Stops at the edge of a method or lambda so we don't look past it.
        private static StatementSyntax FindEnclosingLoopBody(SyntaxNode node)
        {
            foreach (var ancestor in node.Ancestors())
            {
                switch (ancestor)
                {
                    case ForStatementSyntax forLoop: return forLoop.Statement;
                    case CommonForEachStatementSyntax forEach: return forEach.Statement;
                    case WhileStatementSyntax whileLoop: return whileLoop.Statement;
                    case DoStatementSyntax doLoop: return doLoop.Statement;

                    case BaseMethodDeclarationSyntax _:
                    case LocalFunctionStatementSyntax _:
                    case AnonymousFunctionExpressionSyntax _:
                        return null;
                }
            }
            return null;
        }

        // True if the variable was declared inside the loop body.
        private static bool IsDeclaredInside(
            ExpressionSyntax target, SyntaxNode loopBody, SyntaxNodeAnalysisContext context)
        {
            var local = context.SemanticModel
                .GetSymbolInfo(target, context.CancellationToken).Symbol as ILocalSymbol;
            if (local == null)
                return false;

            foreach (var reference in local.DeclaringSyntaxReferences)
            {
                if (reference.SyntaxTree == loopBody.SyntaxTree
                    && loopBody.Span.Contains(reference.Span))
                    return true;
            }
            return false;
        }
    }
}