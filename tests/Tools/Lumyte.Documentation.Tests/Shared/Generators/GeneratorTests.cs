using System.Reflection;
using System.Runtime.Loader;
using Lumyte.Documentation.Generators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using Xunit;

namespace Lumyte.Documentation.Tests.Generators;

/// <summary>Checks real generated compilation, diagnostics, incremental updates and execution.</summary>
public sealed partial class GeneratorTests
{
    private const string Path = "/repo/docs/features/example.md";
    private const string Block = "<!-- lumyte:run -->\n```csharp\nint value = 1;\nif (value != 1) throw new System.InvalidOperationException();\n```";

    private static (GeneratorDriverRunResult Run, Compilation Compilation) Generate(string document, string mode = "Examples", MetadataReference? sample = null, bool declarationsOnly = false, bool catalogOnly = false)
    {
        CSharpCompilation input = CreateCompilation(sample);
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            generators: [new DocumentationGenerator().AsSourceGenerator()],
            additionalTexts: [new Markdown(Path, document)],
            optionsProvider: new Options(mode, declarationsOnly, catalogOnly));
        driver = driver.RunGeneratorsAndUpdateCompilation(input, out Compilation output, out _);
        return (driver.GetRunResult(), output);
    }

    private static CSharpCompilation CreateCompilation(MetadataReference? sample = null)
    {
        string[] paths = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(System.IO.Path.PathSeparator);
        IEnumerable<MetadataReference> references = paths.Select(path => MetadataReference.CreateFromFile(path));
        if (sample is not null)
        {
            references = references.Append(sample);
        }

        return CSharpCompilation.Create(
            "Documentation_" + Guid.NewGuid().ToString("N"),
            [CSharpSyntaxTree.ParseText("global using System; global using System.Threading.Tasks;")],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    }

    private static Assembly Emit(Compilation compilation)
    {
        using var stream = new MemoryStream();
        Microsoft.CodeAnalysis.Emit.EmitResult result = compilation.Emit(stream);
        Assert.True(result.Success, string.Join(Environment.NewLine, result.Diagnostics));
        stream.Position = 0;
        return AssemblyLoadContext.Default.LoadFromStream(stream);
    }

    private sealed class Markdown(string path, string text) : AdditionalText
    {
        public override string Path => path;

        public override SourceText GetText(CancellationToken cancellationToken = default) => SourceText.From(text);
    }

    private sealed class Options(string mode, bool declarationsOnly, bool catalogOnly) : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions { get; } = new Global(mode);

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => GlobalOptions;

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => new FileOptions(declarationsOnly, catalogOnly);
    }

    private sealed class FileOptions(bool declarationsOnly, bool catalogOnly) : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, out string value)
        {
            value = key switch
            {
                "build_metadata.AdditionalFiles.LumyteDocumentationDeclarationsOnly" => declarationsOnly ? "true" : "false",
                "build_metadata.AdditionalFiles.LumyteDocumentationCatalogOnly" => catalogOnly ? "true" : "false",
                _ => string.Empty,
            };
            return value.Length != 0;
        }
    }

    private sealed class Global(string mode) : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, out string value)
        {
            value = mode;
            return key == "build_property.LumyteDocumentationMode";
        }
    }
}
