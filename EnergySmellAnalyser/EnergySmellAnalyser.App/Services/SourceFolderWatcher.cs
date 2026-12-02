using System.IO;
using System.Windows.Threading;

namespace EnergySmellAnalyser.App.Services
{
    /// <summary>
    /// Watches a folder for saved, created, deleted or renamed .cs files (ignoring bin and obj)
    /// and reports them on the UI thread once things have been quiet for a moment, so a burst
    /// of saves from an editor triggers one notification.
    /// </summary>
    public sealed class SourceFolderWatcher : IDisposable
    {
        private static readonly TimeSpan QuietPeriod = TimeSpan.FromMilliseconds(800);

        private readonly DispatcherTimer _debounce;
        private readonly HashSet<string> _pending = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly object _lock = new object();
        private FileSystemWatcher? _watcher;
        private string? _root;

        /// <summary>Raised on the UI thread with the paths that changed (empty if the watcher overflowed).</summary>
        public event Action<IReadOnlyCollection<string>>? FilesChanged;

        public SourceFolderWatcher(Dispatcher dispatcher)
        {
            _debounce = new DispatcherTimer(QuietPeriod, DispatcherPriority.Background, OnQuiet, dispatcher);
            _debounce.Stop();
        }

        public string? Root => _root;

        public void Watch(string rootFolder)
        {
            if (_watcher != null && string.Equals(_root, rootFolder, StringComparison.OrdinalIgnoreCase))
                return;

            StopWatching();
            _root = rootFolder;
            try
            {
                var watcher = new FileSystemWatcher(rootFolder, "*.cs")
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
                    InternalBufferSize = 64 * 1024,
                };
                watcher.Changed += (_, e) => Queue(e.FullPath);
                watcher.Created += (_, e) => Queue(e.FullPath);
                watcher.Deleted += (_, e) => Queue(e.FullPath);
                watcher.Renamed += (_, e) => { Queue(e.OldFullPath); Queue(e.FullPath); };
                watcher.Error += (_, _) => Queue(null); // buffer overflow: treat as "something changed"
                watcher.EnableRaisingEvents = true;
                _watcher = watcher;
            }
            catch (Exception)
            {
                // Watching is a convenience; if the folder can't be watched, manual Analyse still works.
                _watcher = null;
            }
        }

        public void StopWatching()
        {
            _watcher?.Dispose();
            _watcher = null;
            _root = null;
            lock (_lock)
                _pending.Clear();
            _debounce.Dispatcher.BeginInvoke(() => _debounce.Stop());
        }

        private void Queue(string? path)
        {
            if (path != null)
            {
                if (!path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || IsInSkippedFolder(path))
                    return;
            }

            lock (_lock)
                _pending.Add(path ?? string.Empty);

            // Restart the quiet-period timer on the UI thread.
            _debounce.Dispatcher.BeginInvoke(() =>
            {
                _debounce.Stop();
                _debounce.Start();
            });
        }

        private void OnQuiet(object? sender, EventArgs e)
        {
            _debounce.Stop();
            List<string> paths;
            lock (_lock)
            {
                if (_pending.Count == 0)
                    return;
                paths = _pending.Where(p => p.Length > 0).ToList();
                _pending.Clear();
            }
            FilesChanged?.Invoke(paths);
        }

        private bool IsInSkippedFolder(string path)
        {
            if (_root == null)
                return false;
            var relative = Path.GetRelativePath(_root, path);
            return relative
                .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .SkipLast(1)
                .Any(part => part.Equals("bin", StringComparison.OrdinalIgnoreCase)
                          || part.Equals("obj", StringComparison.OrdinalIgnoreCase));
        }

        public void Dispose()
        {
            _watcher?.Dispose();
            _watcher = null;
            _debounce.Stop();
        }
    }
}
