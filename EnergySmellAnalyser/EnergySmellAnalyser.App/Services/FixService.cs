using System.IO;
using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.Text;

namespace EnergySmellAnalyser.App.Services
{
    /// <summary>What the fix for a finding would do, without touching any file.</summary>
    public sealed class FixPreview
    {
        public bool IsAvailable { get; init; }
        public string? Title { get; init; }
        public string BeforeText { get; init; } = string.Empty;
        public string? AfterText { get; init; }
        public string? UnavailableReason { get; init; }
    }

    public enum FixOutcome
    {
        Applied,
        NotAvailable,
        FileChanged,
        Failed,
    }

    public sealed class FixApplyResult
    {
        public FixApplyResult(FixOutcome outcome, string message, IReadOnlyList<string>? changedFiles = null)
        {
            Outcome = outcome;
            Message = message;
            ChangedFiles = changedFiles ?? Array.Empty<string>();
        }

        public FixOutcome Outcome { get; }
        public string Message { get; }
        public IReadOnlyList<string> ChangedFiles { get; }
    }

    public sealed class FixService
    {
        private const int MaxSnippetLines = 40;

        // Only the fix providers that exist in the CodeFixes project.
        private static readonly ImmutableArray<CodeFixProvider> Providers =
            ImmutableArray.Create<CodeFixProvider>(new StringConcatFixProvider(), new CountAnyFixProvider());

        private readonly object _cacheLock = new object();
        private AnalysisResult? _cachedSnapshot;
        private Solution? _cachedSolution;

        public static CodeFixProvider? FindProvider(string diagnosticId) =>
            Providers.FirstOrDefault(p => p.FixableDiagnosticIds.Contains(diagnosticId));

        /// <summary>Works out the fix for a finding against the analysed text, for display only.</summary>
        public async Task<FixPreview> PreviewAsync(AnalysisResult snapshot, Finding finding, CancellationToken ct)
        {
            var before = ExtractLines(finding.File.Text, finding.Diagnostic.Location.SourceSpan);

            try
            {
                var solution = GetSnapshotSolution(snapshot);
                var document = FindDocument(solution, finding.File.Path);
                if (document == null)
                    return Unavailable(before, "The file is no longer part of the scanned set.");

                var action = await GetCodeActionAsync(document, finding.Diagnostic, ct).ConfigureAwait(false);
                if (action == null)
                {
                    return Unavailable(before, FindProvider(finding.RuleId) == null
                        ? "There is no automatic fix for this rule."
                        : "The automatic fix can't safely be applied to this code, so it isn't offered here.");
                }

                var changedSolution = await GetChangedSolutionAsync(action, ct).ConfigureAwait(false);
                var changedDocument = changedSolution?.GetDocument(document.Id);
                if (changedDocument == null)
                    return Unavailable(before, "The fix didn't produce any change.");

                var (oldSnippet, newSnippet) = await BuildSnippetsAsync(
                    document, changedDocument, finding.Diagnostic.Location.SourceSpan, ct).ConfigureAwait(false);

                return new FixPreview
                {
                    IsAvailable = true,
                    Title = action.Title,
                    BeforeText = oldSnippet,
                    AfterText = newSnippet,
                };
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return Unavailable(before, "The fix couldn't be prepared: " + ex.Message);
            }
        }

        /// <summary>
        /// Builds a fresh workspace from the files on disk, runs the fix provider for the finding,
        /// applies the resulting code action and writes the changed documents back to disk.
        /// </summary>
        public async Task<FixApplyResult> ApplyAsync(AnalysisResult snapshot, Finding finding, CancellationToken ct)
        {
            try
            {
                if (!File.Exists(finding.File.Path))
                    return new FixApplyResult(FixOutcome.FileChanged, $"{finding.File.RelativePath} no longer exists.");

                // Read the current disk contents for every scanned file.
                var current = new List<ScannedFile>(snapshot.Files.Count);
                foreach (var file in snapshot.Files)
                {
                    if (!File.Exists(file.Path))
                        continue;
                    var text = RoslynSetup.ReadSource(file.Path, out var encoding);
                    current.Add(new ScannedFile(file.Path, file.RelativePath, text, encoding));
                }

                var target = current.FirstOrDefault(f => PathEquals(f.Path, finding.File.Path));
                if (target == null || !target.Text.ContentEquals(finding.File.Text))
                {
                    return new FixApplyResult(FixOutcome.FileChanged,
                        $"{finding.File.RelativePath} has changed since it was analysed, so the fix wasn't applied. Re-analysing now.");
                }

                using var workspace = CreateWorkspace(current, out var originalSolution);
                var document = FindDocument(originalSolution, finding.File.Path)!;

                var action = await GetCodeActionAsync(document, finding.Diagnostic, ct).ConfigureAwait(false);
                if (action == null)
                    return new FixApplyResult(FixOutcome.NotAvailable, "No automatic fix is available for this finding.");

                var operations = await action.GetOperationsAsync(ct).ConfigureAwait(false);
                var applyChanges = operations.OfType<ApplyChangesOperation>().FirstOrDefault();
                if (applyChanges == null)
                    return new FixApplyResult(FixOutcome.NotAvailable, "The fix didn't produce any change.");

                applyChanges.Apply(workspace, ct);
                var newSolution = workspace.CurrentSolution;

                var changedIds = newSolution.GetChanges(originalSolution)
                    .GetProjectChanges()
                    .SelectMany(p => p.GetChangedDocuments())
                    .ToList();

                if (changedIds.Count == 0)
                    return new FixApplyResult(FixOutcome.NotAvailable, "The fix didn't produce any change.");

                var encodingByPath = current.ToDictionary(f => f.Path, f => f.Encoding, StringComparer.OrdinalIgnoreCase);
                var written = new List<string>();
                foreach (var id in changedIds)
                {
                    var changed = newSolution.GetDocument(id);
                    if (changed?.FilePath == null)
                        continue;

                    var newText = await changed.GetTextAsync(ct).ConfigureAwait(false);
                    var encoding = encodingByPath.TryGetValue(changed.FilePath, out var e) ? e : new UTF8Encoding(false);
                    File.WriteAllText(changed.FilePath, newText.ToString(), encoding);
                    written.Add(changed.FilePath);
                }

                var names = string.Join(", ", written.Select(Path.GetFileName));
                return new FixApplyResult(FixOutcome.Applied, $"Applied “{action.Title}” to {names}.", written);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return new FixApplyResult(FixOutcome.Failed, "The fix couldn't be applied: " + ex.Message);
            }
        }

        // ---------------------------------------------------------------------

        private Solution GetSnapshotSolution(AnalysisResult snapshot)
        {
            lock (_cacheLock)
            {
                if (!ReferenceEquals(_cachedSnapshot, snapshot) || _cachedSolution == null)
                {
                    // The workspace isn't disposed while its solution is cached: it holds no files or handles.
                    CreateWorkspace(snapshot.Files, out var solution);
                    _cachedSnapshot = snapshot;
                    _cachedSolution = solution;
                }
                return _cachedSolution;
            }
        }

        private static AdhocWorkspace CreateWorkspace(IReadOnlyList<ScannedFile> files, out Solution solution)
        {
            var workspace = new AdhocWorkspace();
            var projectId = ProjectId.CreateNewId();
            var projectInfo = ProjectInfo.Create(
                projectId,
                VersionStamp.Create(),
                name: "ScannedFiles",
                assemblyName: "EnergySmellScan",
                language: LanguageNames.CSharp,
                compilationOptions: RoslynSetup.CompilationOptions,
                parseOptions: RoslynSetup.ParseOptions,
                metadataReferences: RoslynSetup.References);

            var newSolution = workspace.CurrentSolution.AddProject(projectInfo);
            foreach (var file in files)
            {
                newSolution = newSolution.AddDocument(
                    DocumentId.CreateNewId(projectId, file.RelativePath),
                    Path.GetFileName(file.Path),
                    file.Text,
                    filePath: file.Path);
            }

            if (!workspace.TryApplyChanges(newSolution))
                throw new InvalidOperationException("Couldn't set up the Roslyn workspace.");

            solution = workspace.CurrentSolution;
            return workspace;
        }

        private static Document? FindDocument(Solution solution, string path) =>
            solution.Projects
                .SelectMany(p => p.Documents)
                .FirstOrDefault(d => d.FilePath != null && PathEquals(d.FilePath, path));

        private static async Task<CodeAction?> GetCodeActionAsync(Document document, Diagnostic diagnostic, CancellationToken ct)
        {
            var provider = FindProvider(diagnostic.Id);
            if (provider == null)
                return null;

            var actions = new List<CodeAction>();
            var context = new CodeFixContext(
                document,
                diagnostic,
                (action, _) => { lock (actions) actions.Add(action); },
                ct);

            await provider.RegisterCodeFixesAsync(context).ConfigureAwait(false);
            lock (actions)
                return actions.FirstOrDefault();
        }

        private static async Task<Solution?> GetChangedSolutionAsync(CodeAction action, CancellationToken ct)
        {
            var operations = await action.GetOperationsAsync(ct).ConfigureAwait(false);
            return operations.OfType<ApplyChangesOperation>().FirstOrDefault()?.ChangedSolution;
        }

        private static async Task<(string Before, string After)> BuildSnippetsAsync(
            Document oldDocument, Document newDocument, TextSpan diagnosticSpan, CancellationToken ct)
        {
            var oldText = await oldDocument.GetTextAsync(ct).ConfigureAwait(false);
            var newText = await newDocument.GetTextAsync(ct).ConfigureAwait(false);
            var changes = (await newDocument.GetTextChangesAsync(oldDocument, ct).ConfigureAwait(false)).ToList();

            if (changes.Count == 0)
                return (ExtractLines(oldText, diagnosticSpan), ExtractLines(oldText, diagnosticSpan));

            int start = Math.Min(changes.Min(c => c.Span.Start), diagnosticSpan.Start);
            int oldEnd = Math.Max(changes.Max(c => c.Span.End), diagnosticSpan.End);
            int delta = changes.Sum(c => (c.NewText?.Length ?? 0) - c.Span.Length);
            int newEnd = Math.Max(start, oldEnd + delta);

            return (ExtractLines(oldText, TextSpan.FromBounds(start, oldEnd)),
                    ExtractLines(newText, TextSpan.FromBounds(start, Math.Min(newEnd, newText.Length))));
        }

        /// <summary>The whole lines covering a span, with common indentation removed.</summary>
        private static string ExtractLines(SourceText text, TextSpan span)
        {
            int start = Math.Clamp(span.Start, 0, text.Length);
            int end = Math.Clamp(span.End, start, text.Length);

            // A span ending right at the start of a line shouldn't drag that line in.
            var endLine = text.Lines.GetLineFromPosition(end);
            if (end > start && end == endLine.Start && endLine.LineNumber > 0)
                endLine = text.Lines[endLine.LineNumber - 1];
            var startLine = text.Lines.GetLineFromPosition(start);

            var lines = new List<string>();
            for (int i = startLine.LineNumber; i <= endLine.LineNumber; i++)
                lines.Add(text.Lines[i].ToString().TrimEnd());

            // Drop blank lines at either edge.
            while (lines.Count > 1 && lines[0].Length == 0) lines.RemoveAt(0);
            while (lines.Count > 1 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);

            int indent = lines
                .Where(l => l.Length > 0)
                .Select(l => l.Length - l.TrimStart().Length)
                .DefaultIfEmpty(0)
                .Min();

            var trimmed = lines.Select(l => l.Length >= indent ? l.Substring(indent) : l.TrimStart()).ToList();
            if (trimmed.Count > MaxSnippetLines)
            {
                trimmed = trimmed.Take(MaxSnippetLines).ToList();
                trimmed.Add("…");
            }
            return string.Join(Environment.NewLine, trimmed);
        }

        private static FixPreview Unavailable(string before, string reason) =>
            new FixPreview { IsAvailable = false, BeforeText = before, UnavailableReason = reason };

        private static bool PathEquals(string a, string b) =>
            string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
    }
}
