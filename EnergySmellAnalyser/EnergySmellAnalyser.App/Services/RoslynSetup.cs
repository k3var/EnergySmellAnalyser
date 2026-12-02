using System.IO;
using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace EnergySmellAnalyser.App.Services
{
    /// <summary>Shared Roslyn settings so analysis and fixes see the same compilation.</summary>
    public static class RoslynSetup
    {
        public static readonly CSharpParseOptions ParseOptions =
            new CSharpParseOptions(LanguageVersion.Latest);

        public static readonly CSharpCompilationOptions CompilationOptions =
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true, concurrentBuild: true);

        public static ImmutableArray<DiagnosticAnalyzer> CreateAnalyzers() =>
            ImmutableArray.Create<DiagnosticAnalyzer>(new StringConcatLoopAnalyser(), new CountAnyAnalyser());

        private static readonly Lazy<ImmutableArray<MetadataReference>> LazyReferences =
            new Lazy<ImmutableArray<MetadataReference>>(LoadTrustedPlatformReferences, isThreadSafe: true);

        /// <summary>Framework references taken from the running app's trusted platform assemblies.</summary>
        public static ImmutableArray<MetadataReference> References => LazyReferences.Value;

        private static ImmutableArray<MetadataReference> LoadTrustedPlatformReferences()
        {
            var paths = (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string ?? string.Empty)
                .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);

            var builder = ImmutableArray.CreateBuilder<MetadataReference>(paths.Length);
            foreach (var path in paths)
            {
                try
                {
                    builder.Add(MetadataReference.CreateFromFile(path));
                }
                catch (Exception)
                {
                    // Not a readable managed assembly; skip it.
                }
            }
            return builder.ToImmutable();
        }

        /// <summary>Reads a source file, remembering whether it had a UTF-8 BOM so it can be written back the same way.</summary>
        public static SourceText ReadSource(string path, out Encoding writeEncoding)
        {
            var bytes = File.ReadAllBytes(path);
            bool utf8Bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;

            using var stream = new MemoryStream(bytes, writable: false);
            var text = SourceText.From(stream, new UTF8Encoding(false));

            writeEncoding = text.Encoding is UTF8Encoding || text.Encoding == null
                ? new UTF8Encoding(utf8Bom)
                : text.Encoding;
            return text;
        }
    }
}
