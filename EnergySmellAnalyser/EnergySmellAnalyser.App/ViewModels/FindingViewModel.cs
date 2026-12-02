using System.IO;
using System.Windows;
using EnergySmellAnalyser.App.Models;
using EnergySmellAnalyser.App.Services;

namespace EnergySmellAnalyser.App.ViewModels
{
    public enum FixState
    {
        Checking,
        Available,
        Unavailable,
    }

    public sealed class FindingViewModel : ObservableObject
    {
        private FixState _fixState = FixState.Checking;
        private string _fixTitle;
        private string _beforeText = string.Empty;
        private string _afterText = string.Empty;
        private string? _fixUnavailableReason;

        public FindingViewModel(Finding finding)
        {
            Finding = finding;
            Rule = RuleCatalog.Get(finding.RuleId);
            Energy = EnergyPreviewData.For(finding.RuleId);
            _fixTitle = Rule.FixTitle;

            // Show the flagged line straight away; the full before/after arrives with the fix preview.
            var lines = finding.File.Text.Lines;
            if (finding.Line - 1 < lines.Count)
                _beforeText = lines[finding.Line - 1].ToString().Trim();
        }

        public Finding Finding { get; }
        public RuleInfo Rule { get; }
        public EnergyEstimate Energy { get; }

        // List columns
        public string FileName => Path.GetFileName(Finding.File.Path);
        public string RelativePath => Finding.File.RelativePath;
        public int Line => Finding.Line;
        public string RuleId => Finding.RuleId;
        public string Message => Finding.Message;
        public string Location => $"{RelativePath}  ·  line {Line}, column {Finding.Column}";

        // Energy preview
        public string EnergyBadgeText => EnergyPreviewData.BadgeText;
        public string EnergyFootnote => EnergyPreviewData.Footnote;
        public GridLength AfterBarWidth => new GridLength(Energy.AfterRatio, GridUnitType.Star);
        public GridLength AfterBarRemainder => new GridLength(1 - Energy.AfterRatio, GridUnitType.Star);

        // Fix
        public bool PreviewLoaded { get; private set; }

        public FixState FixState
        {
            get => _fixState;
            private set
            {
                if (SetProperty(ref _fixState, value))
                {
                    OnPropertyChanged(nameof(CanApplyFix));
                    OnPropertyChanged(nameof(IsCheckingFix));
                    OnPropertyChanged(nameof(FixButtonText));
                    OnPropertyChanged(nameof(HasAfterPreview));
                }
            }
        }

        public bool CanApplyFix => FixState == FixState.Available;
        public bool IsCheckingFix => FixState == FixState.Checking;
        public bool HasAfterPreview => FixState == FixState.Available;

        public string FixTitle
        {
            get => _fixTitle;
            private set
            {
                if (SetProperty(ref _fixTitle, value))
                    OnPropertyChanged(nameof(FixButtonText));
            }
        }

        public string FixButtonText => FixState == FixState.Checking ? "Checking fix…" : FixTitle;

        public string BeforeText
        {
            get => _beforeText;
            private set => SetProperty(ref _beforeText, value);
        }

        public string AfterText
        {
            get => _afterText;
            private set => SetProperty(ref _afterText, value);
        }

        public string? FixUnavailableReason
        {
            get => _fixUnavailableReason;
            private set => SetProperty(ref _fixUnavailableReason, value);
        }

        public void ApplyPreview(FixPreview preview)
        {
            BeforeText = preview.BeforeText;
            if (preview.IsAvailable)
            {
                FixTitle = string.IsNullOrWhiteSpace(preview.Title) ? Rule.FixTitle : preview.Title!;
                AfterText = preview.AfterText ?? string.Empty;
                FixUnavailableReason = null;
                FixState = FixState.Available;
            }
            else
            {
                AfterText = string.Empty;
                FixUnavailableReason = preview.UnavailableReason ?? "No automatic fix is available for this finding.";
                FixState = FixState.Unavailable;
            }
            PreviewLoaded = true;
        }
    }
}
