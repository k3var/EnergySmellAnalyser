using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace EnergySmellAnalyser
{
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public class CountAnyAnalyser : DiagnosticAnalyzer
    {
        public const string DiagnosticId = "ESA002";

        private static readonly DiagnosticDescriptor Rule = new DiagnosticDescriptor(
            DiagnosticId,
            "Count() used to check for any element",
            "'{0}' counts every element just to check whether any exist; consider Any()",
            "Energy",
            DiagnosticSeverity.Warning,
            isEnabledByDefault: true);

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterSyntaxNodeAction(
                AnalyseComparison,
                SyntaxKind.GreaterThanExpression,
                SyntaxKind.NotEqualsExpression,
                SyntaxKind.EqualsExpression,
                SyntaxKind.GreaterThanOrEqualExpression);
        }

        private static void AnalyseComparison(SyntaxNodeAnalysisContext context)
        {
            var binary = (BinaryExpressionSyntax)context.Node;

            // 1. Syntax: does it look like "x.Count() > 0" (or != 0, >= 1, == 0)?
            InvocationExpressionSyntax invocation;
            bool wantsAny;
            if (!TryMatch(binary, out invocation, out wantsAny)) return;

            // 2. Semantics: is it really the LINQ Count() extension method?
            var method = context.SemanticModel
                .GetSymbolInfo(invocation, context.CancellationToken).Symbol as IMethodSymbol;
            if (method == null
                || method.MethodKind != MethodKind.ReducedExtension
                || method.Name != "Count"
                || method.ContainingType?.ToDisplayString() != "System.Linq.Enumerable") return;

            // 3. Skip arrays and collections, where Count is already cheap
            var source = ((MemberAccessExpressionSyntax)invocation.Expression).Expression;
            var type = context.SemanticModel.GetTypeInfo(source, context.CancellationToken).Type;
            if (type == null || HasCheapCount(type)) return;

            context.ReportDiagnostic(Diagnostic.Create(Rule, binary.GetLocation(), source.ToString()));
        }

        // Shared with the code fix so both agree on what the pattern is.
        public static bool TryMatch(
            BinaryExpressionSyntax binary,
            out InvocationExpressionSyntax invocation,
            out bool wantsAny)
        {
            wantsAny = false;
            invocation = binary.Left as InvocationExpressionSyntax;
            if (invocation == null) return false;

            var member = invocation.Expression as MemberAccessExpressionSyntax;
            if (member == null || member.Name.Identifier.ValueText != "Count") return false;

            var literal = binary.Right as LiteralExpressionSyntax;
            if (literal == null || !(literal.Token.Value is int)) return false;
            int value = (int)literal.Token.Value;

            var kind = binary.Kind();
            if ((kind == SyntaxKind.GreaterThanExpression || kind == SyntaxKind.NotEqualsExpression) && value == 0)
            {
                wantsAny = true;     // x.Count() > 0  /  x.Count() != 0
                return true;
            }
            if (kind == SyntaxKind.GreaterThanOrEqualExpression && value == 1)
            {
                wantsAny = true;     // x.Count() >= 1
                return true;
            }
            if (kind == SyntaxKind.EqualsExpression && value == 0)
            {
                wantsAny = false;    // x.Count() == 0  ->  !x.Any()
                return true;
            }
            return false;
        }

        private static bool HasCheapCount(ITypeSymbol type)
        {
            if (type is IArrayTypeSymbol) return true;
            if (IsCollectionInterface(type)) return true;
            return type.AllInterfaces.Any(i => IsCollectionInterface(i));
        }

        private static bool IsCollectionInterface(ITypeSymbol type)
        {
            var name = type.OriginalDefinition.ToDisplayString();
            return name == "System.Collections.ICollection"
                || name == "System.Collections.Generic.ICollection<T>"
                || name == "System.Collections.Generic.IReadOnlyCollection<T>";
        }
    }
}