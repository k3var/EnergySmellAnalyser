namespace EnergySmellAnalyser.App.Models
{
    /// <summary>Static, human-readable information about each rule.</summary>
    public sealed record RuleInfo(string Id, string Name, string Explanation, string FixTitle);

    public static class RuleCatalog
    {
        private static readonly Dictionary<string, RuleInfo> Rules = new(StringComparer.Ordinal)
        {
            [StringConcatLoopAnalyser.DiagnosticId] = new RuleInfo(
                StringConcatLoopAnalyser.DiagnosticId,
                "String concatenation in a loop",
                "Strings in .NET are immutable, so every += allocates a brand-new string and copies " +
                "everything built so far. Inside a loop the copying grows with every iteration, which " +
                "means quadratic CPU work, lots of short-lived memory and extra garbage-collector runs. " +
                "A StringBuilder appends into a reusable buffer instead, doing the same job with far " +
                "less work and energy.",
                "Use StringBuilder"),

            [CountAnyAnalyser.DiagnosticId] = new RuleInfo(
                CountAnyAnalyser.DiagnosticId,
                "Count() used to check for any element",
                "On a lazily evaluated sequence, Count() walks every single element just to produce a " +
                "number, even though the code only needs to know whether there is at least one. Any() " +
                "stops at the first element, so the work stays constant instead of growing with the " +
                "size of the sequence: fewer CPU cycles and less energy for the same answer.",
                "Use Any()"),
        };

        public static RuleInfo Get(string id) =>
            Rules.TryGetValue(id, out var rule)
                ? rule
                : new RuleInfo(id, id, "No description is available for this rule.", "Apply fix");
    }
}
