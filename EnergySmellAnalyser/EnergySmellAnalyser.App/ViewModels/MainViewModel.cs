using System.IO;
using System.Collections.ObjectModel;
using System.Windows.Input;
using EnergySmellAnalyser.App.Services;
using Microsoft.Win32;

namespace EnergySmellAnalyser.App.ViewModels
{
    public enum BannerKind
    {
        Info,
        Success,
        Error,
    }

    public sealed class MainViewModel : ObservableObject
    {
        private readonly AnalysisService _analysis = new AnalysisService();
        private readonly FixService _fixes = new FixService();

        private CancellationTokenSource? _analysisCts;
        private AnalysisResult? _snapshot;

        private string _folderPath = string.Empty;
        private bool _isBusy;
        private bool _isApplyingFix;
        private string _busyText = string.Empty;
        private bool _hasAnalysed;
        private FindingViewModel? _selectedFinding;
        private int _filesScanned;
        private int _rulesTriggered;
        private string? _bannerText;
        private BannerKind _bannerKind;

        public MainViewModel()
        {
            BrowseCommand = new RelayCommand(Browse, () => !IsBusy);
            AnalyseCommand = new RelayCommand(() => AnalyseAsync(), () => !IsBusy && !string.IsNullOrWhiteSpace(FolderPath));
            ApplyFixCommand = new RelayCommand(ApplyFixAsync,
                () => !IsBusy && !IsApplyingFix && SelectedFinding?.CanApplyFix == true);
            DismissBannerCommand = new RelayCommand(() => BannerText = null);
        }

        public ObservableCollection<FindingViewModel> Findings { get; } = new ObservableCollection<FindingViewModel>();

        public ICommand BrowseCommand { get; }
        public ICommand AnalyseCommand { get; }
        public ICommand ApplyFixCommand { get; }
        public ICommand DismissBannerCommand { get; }

        public string FolderPath
        {
            get => _folderPath;
            set => SetProperty(ref _folderPath, value);
        }

        public bool IsBusy
        {
            get => _isBusy;
            private set
            {
                if (SetProperty(ref _isBusy, value))
                    RaiseStateChanged();
            }
        }

        public bool IsApplyingFix
        {
            get => _isApplyingFix;
            private set => SetProperty(ref _isApplyingFix, value);
        }

        public string BusyText
        {
            get => _busyText;
            private set => SetProperty(ref _busyText, value);
        }

        public bool HasAnalysed
        {
            get => _hasAnalysed;
            private set
            {
                if (SetProperty(ref _hasAnalysed, value))
                    RaiseStateChanged();
            }
        }

        public FindingViewModel? SelectedFinding
        {
            get => _selectedFinding;
            set
            {
                if (SetProperty(ref _selectedFinding, value))
                {
                    OnPropertyChanged(nameof(HasSelection));
                    if (value != null)
                        _ = LoadPreviewAsync(value);
                }
            }
        }

        public bool HasSelection => SelectedFinding != null;

        public int TotalFindings => Findings.Count;

        public int FilesScanned
        {
            get => _filesScanned;
            private set => SetProperty(ref _filesScanned, value);
        }

        public int RulesTriggered
        {
            get => _rulesTriggered;
            private set => SetProperty(ref _rulesTriggered, value);
        }

        /// <summary>Before the first analysis: invite the user to pick a folder.</summary>
        public bool ShowIntro => !HasAnalysed && !IsBusy;

        /// <summary>After an analysis that found nothing.</summary>
        public bool ShowEmptyState => HasAnalysed && !IsBusy && Findings.Count == 0;

        public string? BannerText
        {
            get => _bannerText;
            private set
            {
                if (SetProperty(ref _bannerText, value))
                    OnPropertyChanged(nameof(HasBanner));
            }
        }

        public BannerKind BannerKind
        {
            get => _bannerKind;
            private set => SetProperty(ref _bannerKind, value);
        }

        public bool HasBanner => !string.IsNullOrEmpty(BannerText);

        // ---------------------------------------------------------------------

        private void Browse()
        {
            var dialog = new OpenFolderDialog
            {
                Title = "Choose a folder containing C# source",
            };
            if (Directory.Exists(FolderPath))
                dialog.InitialDirectory = FolderPath;

            if (dialog.ShowDialog() == true)
            {
                FolderPath = dialog.FolderName;
                _ = AnalyseAsync();
            }
        }

        private async Task AnalyseAsync(int? reselectIndex = null)
        {
            var folder = FolderPath.Trim().Trim('"');
            if (!Directory.Exists(folder))
            {
                ShowBanner(BannerKind.Error, "That folder doesn't exist. Choose a folder with Browse or paste a valid path.");
                return;
            }

            _analysisCts?.Cancel();
            var cts = new CancellationTokenSource();
            _analysisCts = cts;

            IsBusy = true;
            BusyText = "Starting analysis…";
            if (reselectIndex == null)
                BannerText = null;

            var progress = new Progress<string>(text => BusyText = text);
            try
            {
                var result = await Task.Run(() => _analysis.AnalyseAsync(folder, progress, cts.Token), cts.Token);
                if (cts.IsCancellationRequested)
                    return;

                _snapshot = result;
                SelectedFinding = null;
                Findings.Clear();
                foreach (var finding in result.Findings)
                    Findings.Add(new FindingViewModel(finding));

                FilesScanned = result.Files.Count;
                RulesTriggered = result.Findings.Select(f => f.RuleId).Distinct().Count();
                HasAnalysed = true;

                if (Findings.Count > 0)
                {
                    int index = Math.Clamp(reselectIndex ?? 0, 0, Findings.Count - 1);
                    SelectedFinding = Findings[index];
                }

                if (result.Files.Count == 0)
                    ShowBanner(BannerKind.Info, "No .cs files were found in that folder (bin and obj folders are skipped).");
            }
            catch (OperationCanceledException)
            {
                // A newer analysis replaced this one.
            }
            catch (Exception ex)
            {
                ShowBanner(BannerKind.Error, "Analysis failed: " + ex.Message);
            }
            finally
            {
                if (ReferenceEquals(_analysisCts, cts))
                {
                    IsBusy = false;
                    BusyText = string.Empty;
                }
                RaiseStateChanged();
            }
        }

        private async Task LoadPreviewAsync(FindingViewModel finding)
        {
            var snapshot = _snapshot;
            if (finding.PreviewLoaded || snapshot == null)
                return;

            try
            {
                var preview = await Task.Run(() => _fixes.PreviewAsync(snapshot, finding.Finding, CancellationToken.None));
                finding.ApplyPreview(preview);
            }
            catch (Exception ex)
            {
                finding.ApplyPreview(new FixPreview
                {
                    IsAvailable = false,
                    BeforeText = finding.BeforeText,
                    UnavailableReason = "The fix couldn't be prepared: " + ex.Message,
                });
            }
            CommandManager.InvalidateRequerySuggested();
        }

        private async Task ApplyFixAsync()
        {
            var finding = SelectedFinding;
            var snapshot = _snapshot;
            if (finding == null || snapshot == null || !finding.CanApplyFix)
                return;

            int index = Findings.IndexOf(finding);
            IsApplyingFix = true;
            try
            {
                var result = await Task.Run(() => _fixes.ApplyAsync(snapshot, finding.Finding, CancellationToken.None));

                switch (result.Outcome)
                {
                    case FixOutcome.Applied:
                        ShowBanner(BannerKind.Success, result.Message);
                        await AnalyseAsync(index);
                        break;

                    case FixOutcome.FileChanged:
                        ShowBanner(BannerKind.Info, result.Message);
                        await AnalyseAsync(index);
                        break;

                    default:
                        ShowBanner(BannerKind.Error, result.Message);
                        break;
                }
            }
            catch (Exception ex)
            {
                ShowBanner(BannerKind.Error, "The fix couldn't be applied: " + ex.Message);
            }
            finally
            {
                IsApplyingFix = false;
            }
        }

        private void ShowBanner(BannerKind kind, string text)
        {
            BannerKind = kind;
            BannerText = text;
        }

        private void RaiseStateChanged()
        {
            OnPropertyChanged(nameof(TotalFindings));
            OnPropertyChanged(nameof(ShowIntro));
            OnPropertyChanged(nameof(ShowEmptyState));
            CommandManager.InvalidateRequerySuggested();
        }
    }
}
