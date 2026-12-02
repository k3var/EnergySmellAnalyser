using System.Globalization;

namespace EnergySmellAnalyser.App.Models
{
    /// <summary>
    /// Energy figures for one rule.
    /// </summary>
    /// <param name="RuntimeMs">Benchmark runtime of the flagged pattern (before the fix), in milliseconds.</param>
    /// <param name="Watts">Estimated average power draw while running the flagged pattern, in watts.</param>
    /// <param name="ExtraEnergyPercent">How much more energy the flagged pattern uses than the efficient version.</param>
    public sealed record EnergyEstimate(double RuntimeMs, double Watts, double ExtraEnergyPercent)
    {
        public string RuntimeText => RuntimeMs.ToString("0.0", CultureInfo.InvariantCulture) + " ms";
        public string WattsText => Watts.ToString("0.0", CultureInfo.InvariantCulture) + " W";
        public string ExtraEnergyText => "+" + ExtraEnergyPercent.ToString("0", CultureInfo.InvariantCulture) + "%";

        /// <summary>Energy of the efficient version relative to the flagged one (0..1).</summary>
        public double AfterRatio => 100.0 / (100.0 + Math.Max(0, ExtraEnergyPercent));
    }

    /// <summary>
    /// PLACEHOLDER energy numbers, kept in one place so they can be swapped for real
    /// measurements later. Nothing here has been measured.
    /// </summary>
    public static class EnergyPreviewData
    {
        /// <summary>False until the values below come from real measurements.</summary>
        public const bool IsMeasured = false;

        public const string BadgeText = "Preview - not yet measured";

        public const string Footnote =
            "Energy measurement is a planned feature. Values shown are placeholders.";

        private static readonly Dictionary<string, EnergyEstimate> Estimates = new(StringComparer.Ordinal)
        {
            // Placeholder values: replace with benchmark results.
            [StringConcatLoopAnalyser.DiagnosticId] = new EnergyEstimate(RuntimeMs: 184.6, Watts: 14.2, ExtraEnergyPercent: 312),
            [CountAnyAnalyser.DiagnosticId] = new EnergyEstimate(RuntimeMs: 4.1, Watts: 9.6, ExtraEnergyPercent: 58),
        };

        private static readonly EnergyEstimate Unknown = new(0, 0, 0);

        public static EnergyEstimate For(string ruleId) =>
            Estimates.TryGetValue(ruleId, out var estimate) ? estimate : Unknown;
    }
}
