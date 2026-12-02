using System.IO;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace EnergySmellAnalyser.App.Services
{
    public sealed class ScannedFile
    {
        public ScannedFile(string path, string relativePath, SourceText text, Encoding encoding)
        {
            Path = path;
            RelativePath = relativePath;
            Text = text;
            Encoding = encoding;
        }

        public string Path { get; }
        public string RelativePath { get; }
        /// <summary>The text exactly as it was analysed.</summary>
        public SourceText Text { get; }
        public Encoding Encoding { get; }
    }

    public sealed class Finding
    {
        public Finding(ScannedFile file, Diagnostic diagnostic)
        {
            File = file;
            Diagnostic = diagnostic;
            var position = diagnostic.Location.GetLineSpan().StartLinePosition;
            Line = position.Line + 1;
            Column = position.Character + 1;
        }

        public ScannedFile File { get; }
        public Diagnostic Diagnostic { get; }
        public string RuleId => Diagnostic.Id;
        public string Message => Diagnostic.GetMessage();
        public int Line { get; }
        public int Column { get; }
    }

    /// <summary>A completed analysis run: the files that were scanned and what was found in them.</summary>
    public sealed class AnalysisResult
    {
        public AnalysisResult(string rootFolder, IReadOnlyList<ScannedFile> files, IReadOnlyList<Finding> findings)
        {
            RootFolder = rootFolder;
            Files = files;
            Findings = findings;
        }

        public string RootFolder { get; }
        public IReadOnlyList<ScannedFile> Files { get; }
        public IReadOnlyList<Finding> Findings { get; }
    }

    public sealed class AnalysisService
    {
        private static readonly HashSet<string> SkippedFolders =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "bin", "obj" };

        public async Task<AnalysisResult> AnalyseAsync(
            string rootFolder, IProgress<string>? progress, CancellationToken cancellationToken)
        {
            rootFolder = Path.GetFullPath(rootFolder);

            progress?.Report("Finding C# files…");
            var paths = FindSourceFiles(rootFolder);

            progress?.Report($"Reading {paths.Count} file(s)…");
            var files = new List<ScannedFile>(paths.Count);
            var trees = new List<SyntaxTree>(paths.Count);
            foreach (var path in paths)
            {
                cancellationToken.ThrowIfCancellationRequested();
                SourceText text;
                Encoding encoding;
                try
                {
                    text = RoslynSetup.ReadSource(path, out encoding);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    continue; // unreadable file: leave it out of the scan
                }

                var file = new ScannedFile(path, Path.GetRelativePath(rootFolder, path), text, encoding);
                files.Add(file);
                trees.Add(CSharpSyntaxTree.ParseText(text, RoslynSetup.ParseOptions, path, cancellationToken));
            }

            if (files.Count == 0)
                return new AnalysisResult(rootFolder, files, Array.Empty<Finding>());

            progress?.Report("Building compilation…");
            var compilation = CSharpCompilation.Create(
                "EnergySmellScan",
                trees,
                RoslynSetup.References,
                RoslynSetup.CompilationOptions);

            progress?.Report($"Analysing {files.Count} file(s)…");
            var withAnalyzers = new CompilationWithAnalyzers(
                compilation,
                RoslynSetup.CreateAnalyzers(),
                new AnalyzerOptions(System.Collections.Immutable.ImmutableArray<AdditionalText>.Empty),
                cancellationToken);

            var diagnostics = await withAnalyzers.GetAnalyzerDiagnosticsAsync(cancellationToken).ConfigureAwait(false);

            var fileByPath = files.ToDictionary(f => f.Path, StringComparer.OrdinalIgnoreCase);
            var findings = diagnostics
                .Where(d => d.Id == StringConcatLoopAnalyser.DiagnosticId || d.Id == CountAnyAnalyser.DiagnosticId)
                .Where(d => d.Location.IsInSource && d.Location.SourceTree != null)
                .Select(d => fileByPath.TryGetValue(d.Location.SourceTree!.FilePath, out var file)
                    ? new Finding(file, d)
                    : null)
                .Where(f => f != null)
                .Select(f => f!)
                .OrderBy(f => f.File.RelativePath, StringComparer.OrdinalIgnoreCase)
                .ThenBy(f => f.Line)
                .ThenBy(f => f.Column)
                .ToList();

            return new AnalysisResult(rootFolder, files, findings);
        }

        /// <summary>All .cs files under the folder, skipping bin and obj folders.</summary>
        public static List<string> FindSourceFiles(string rootFolder)
        {
            var results = new List<string>();
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = false,
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint,
            };

            var pending = new Stack<string>();
            pending.Push(rootFolder);
            while (pending.Count > 0)
            {
                var folder = pending.Pop();
                results.AddRange(Directory.EnumerateFiles(folder, "*.cs", options));

                foreach (var child in Directory.EnumerateDirectories(folder, "*", options))
                {
                    if (!SkippedFolders.Contains(Path.GetFileName(child)))
                        pending.Push(child);
                }
            }

            results.Sort(StringComparer.OrdinalIgnoreCase);
            return results;
        }
    }
}
