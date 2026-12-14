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
public sealed class GeneratorTests
{
    private const string Path = "/repo/docs/features/example.md";
    private const string Block = "<!-- lumyte:run -->\n```csharp\nint value = 1;\nif (value != 1) throw new System.InvalidOperationException();\n```";

    /// <summary>Separate examples compile with independent locals and lifted using directives.</summary>
    /// <returns>The asynchronous test execution.</returns>
    [Fact]
    public async Task ExamplesCompileAndExecuteIndependentlyAsync()
    {
        const string Document = "<!-- lumyte:example id=first -->\n```csharp\nusing System;\nint value = 1;\nif (value != 1) throw new Exception();\n```\n"
            + "<!-- lumyte:example id=second -->\n```csharp\nusing System;\nint value = 2;\nif (value != 2) throw new Exception();\n```";
        (GeneratorDriverRunResult Run, Compilation Compilation) result = Generate(Document);
        Assert.Empty(result.Run.Diagnostics);
        Assert.Equal(2, result.Run.GeneratedTrees.Length);
        Assembly assembly = Emit(result.Compilation);
        foreach (Type type in assembly.GetExportedTypes())
        {
            var task = (Task)type.GetMethod("RunAsync")!.Invoke(null, null)!;
            await task;
        }
    }

    /// <summary>The single host dispatches document programs by ID without reflection in generated code.</summary>
    /// <returns>The asynchronous test execution.</returns>
    [Fact]
    public async Task ProgramCatalogCompilesAndRunsDocumentedCodeAsync()
    {
        (GeneratorDriverRunResult Run, Compilation Compilation) result = Generate(Block, "Programs");
        Assert.Empty(result.Run.Diagnostics);
        Assembly assembly = Emit(result.Compilation);
        Type catalog = assembly.GetType("Lumyte.Documentation.Examples.SampleProgramCatalog")!;
        var keys = (IReadOnlyList<string>)catalog.GetProperty("Keys")!.GetValue(null)!;
        Assert.Equal("features/example.md#default", Assert.Single(keys));
        var run = (Func<string, Task>)catalog.GetMethod("RunAsync", [typeof(string)])!.CreateDelegate(typeof(Func<string, Task>));
        await run(keys[0]);
        await run(keys[0]);
        await Assert.ThrowsAsync<ArgumentException>(() => run("missing"));
    }

    /// <summary>Helper declarations remain compilation-unit types, not statements hidden inside a method.</summary>
    /// <returns>The asynchronous test execution.</returns>
    [Fact]
    public async Task DocumentedDeclarationsCompileAndRunAsync()
    {
        const string Document = "<!-- lumyte:example id=types -->\n```csharp\nif (new Helper().Value != 7) throw new System.Exception();\n```\n"
            + "<!-- lumyte:declarations -->\n```csharp\nnamespace Lumyte.Documentation.Examples; internal sealed class Helper { internal int Value => 7; }\n```";
        (GeneratorDriverRunResult Run, Compilation Compilation) result = Generate(Document, "Programs");
        Assert.Empty(result.Run.Diagnostics);
        Assembly assembly = Emit(result.Compilation);
        Type catalog = assembly.GetType("Lumyte.Documentation.Examples.SampleProgramCatalog")!;
        var run = (Func<string, Task>)catalog.GetMethod("RunAsync", [typeof(string)])!.CreateDelegate(typeof(Func<string, Task>));
        await run("features/example.md#types");
    }

    /// <summary>The first build phase emits only ordinary declarations for downstream generators.</summary>
    [Fact]
    public void DeclarationPhaseDoesNotEmitExecutableBodies()
    {
        const string Document = "<!-- lumyte:example id=types -->\n```csharp\nthrow new System.Exception();\n```\n"
            + "<!-- lumyte:declarations -->\n```csharp\ninternal sealed class Helper { }\n```";
        (GeneratorDriverRunResult Run, Compilation Compilation) result = Generate(Document, "Declarations");
        Assert.Empty(result.Run.Diagnostics);
        string source = Assert.Single(result.Run.GeneratedTrees).ToString();
        Assert.Contains("class Helper", source, StringComparison.Ordinal);
        Assert.DoesNotContain("throw new", source, StringComparison.Ordinal);
        Assert.DoesNotContain(result.Compilation.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    /// <summary>Top-level exit codes survive migration and local function returns retain their meaning.</summary>
    /// <returns>The asynchronous test execution.</returns>
    [Fact]
    public async Task ProgramCatalogPreservesExitCodesAndArgumentsAsync()
    {
        const string Document = "<!-- lumyte:run -->\n```csharp\nvoid Stop() { return; }\nStop();\nif (args.Length == 0) return;\nreturn int.Parse(args[0]);\n```";
        Assembly assembly = Emit(Generate(Document, "Programs").Compilation);
        Type catalog = assembly.GetType("Lumyte.Documentation.Examples.SampleProgramCatalog")!;
        var run = (Func<string, string[], Task<int>>)catalog.GetMethod("RunAsync", [typeof(string), typeof(string[])])!.CreateDelegate(typeof(Func<string, string[], Task<int>>));
        Assert.Equal(0, await run("features/example.md#default", []));
        Assert.Equal(7, await run("features/example.md#default", ["7"]));
    }

    /// <summary>Documented scheduling and native requirements produce explicit lane traits.</summary>
    [Fact]
    public void DeclaredIntegrationLaneProducesXunitTrait()
    {
        const string Document = "<!-- lumyte:example id=worker lane=integration -->\n```csharp\nawait System.Threading.Tasks.Task.Yield();\n```";
        (GeneratorDriverRunResult Run, Compilation Compilation) result = Generate(Document, "Tests");
        Assert.Empty(result.Run.Diagnostics);
        Assert.Contains("[global::Xunit.Trait(\"Execution\", \"Integration\")]", Assert.Single(result.Run.GeneratedTrees).ToString(), StringComparison.Ordinal);
    }

    /// <summary>A nonzero program exit is a failed generated xUnit test, never a successful task.</summary>
    /// <returns>The asynchronous test execution.</returns>
    [Fact]
    public async Task ProgramTestRejectsNonzeroExitStatusAsync()
    {
        const string Document = "<!-- lumyte:run -->\n```csharp\nreturn 7;\n```";
        Compilation program = Generate(Document, "Programs").Compilation;
        using var image = new MemoryStream();
        Assert.True(program.Emit(image).Success);
        MetadataReference reference = MetadataReference.CreateFromImage(image.ToArray());
        image.Position = 0;
        _ = AssemblyLoadContext.Default.LoadFromStream(image);
        Assembly tests = Emit(Generate(Document, "ProgramTests", reference).Compilation);
        Type test = Assert.Single(tests.GetExportedTypes());
        var task = (Task)test.GetMethod("RunAsync")!.Invoke(Activator.CreateInstance(test), null)!;
        await Assert.ThrowsAsync<Xunit.Sdk.EqualException>(() => task);
    }

    /// <summary>Native discovery of Browser IDs never compiles incompatible APIs or hidden helper types.</summary>
    /// <returns>The asynchronous test execution.</returns>
    [Fact]
    public async Task CatalogOnlyListsBrowserIdsWithoutCompilingTheirCodeAsync()
    {
        const string Document = "<!-- lumyte:example id=browser -->\n```csharp\nMissingBrowserApi.Run();\n```\n"
            + "<!-- lumyte:declarations -->\n```csharp\ninternal class Helper { MissingBrowserType Value; }\n```";
        (GeneratorDriverRunResult Run, Compilation Compilation) result = Generate(Document, "Programs", catalogOnly: true);
        Assert.Empty(result.Run.Diagnostics);
        string source = Assert.Single(result.Run.GeneratedTrees).ToString();
        Assert.DoesNotContain("MissingBrowser", source, StringComparison.Ordinal);
        Assembly assembly = Emit(result.Compilation);
        Type catalog = assembly.GetType("Lumyte.Documentation.Examples.SampleProgramCatalog")!;
        var keys = (IReadOnlyList<string>)catalog.GetProperty("BrowserOnlyKeys")!.GetValue(null)!;
        Assert.Equal("features/example.md#browser", Assert.Single(keys));
        var run = (Func<string, string[], Task<int>>)catalog.GetMethod("RunAsync", [typeof(string), typeof(string[])])!.CreateDelegate(typeof(Func<string, string[], Task<int>>));
        await Assert.ThrowsAsync<PlatformNotSupportedException>(async () => await run(keys[0], []));
        Assert.Empty(Generate(Document, "Declarations", catalogOnly: true).Run.GeneratedTrees);
    }

    /// <summary>Browser-linked shared helpers do not compile the native host program from the same page.</summary>
    [Fact]
    public void DeclarationsOnlySkipsHostSpecificProgramBody()
    {
        const string Document = "<!-- lumyte:example id=native -->\n```csharp\nMissingNativeApi.Run();\n```\n"
            + "<!-- lumyte:declarations -->\n```csharp\ninternal sealed class SharedHelper { }\n```";
        (GeneratorDriverRunResult Run, Compilation Compilation) result = Generate(Document, "Programs", declarationsOnly: true);
        Assert.Empty(result.Run.Diagnostics);
        Assert.DoesNotContain(result.Run.GeneratedTrees, tree => tree.ToString().Contains("MissingNativeApi", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Compilation.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    /// <summary>A documented failed expectation produces a failed task, not a successful wrapper.</summary>
    /// <returns>The asynchronous test execution.</returns>
    [Fact]
    public async Task FailedExpectationPropagatesAsync()
    {
        Assembly assembly = Emit(Generate(Block.Replace("value != 1", "value != 2", StringComparison.Ordinal)).Compilation);
        Type type = Assert.Single(assembly.GetExportedTypes());
        var task = (Task)type.GetMethod("RunAsync")!.Invoke(null, null)!;
        await Assert.ThrowsAsync<InvalidOperationException>(() => task);
    }

    /// <summary>Generated xUnit wrappers reference, rather than duplicate, the sample implementation.</summary>
    [Fact]
    public void TestWrappersCompileAgainstExamples()
    {
        (GeneratorDriverRunResult Run, Compilation Compilation) examples = Generate(Block);
        using var stream = new MemoryStream();
        Assert.True(examples.Compilation.Emit(stream).Success);
        MetadataReference sample = MetadataReference.CreateFromImage(stream.ToArray());
        (GeneratorDriverRunResult Run, Compilation Compilation) tests = Generate(Block, "Tests", sample);
        Assert.Empty(tests.Run.Diagnostics);
        string source = Assert.Single(tests.Run.GeneratedTrees).ToString();
        Assert.Contains("[global::Xunit.Fact]", source, StringComparison.Ordinal);
        Assert.DoesNotContain("int value", source, StringComparison.Ordinal);
        Assert.DoesNotContain(tests.Compilation.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    /// <summary>Incomplete, ambiguous and unmarked documents fail during the build.</summary>
    /// <param name="document">The malformed Markdown.</param>
    [Theory]
    [InlineData("<!-- lumyte:example id=counter kind=signals -->\n```csharp\nreturn null;\n```")]
    [InlineData("<!-- lumyte:verify -->\n```csharp\nint x = 1;\n```")]
    [InlineData("<!-- lumyte:example id=shape kind=drawing2d -->\n```csharp\nreturn null;\n```")]
    [InlineData("")]
    [InlineData("<!-- lumyte:run -->")]
    [InlineData("<!-- lumyte:run -->\n```csharp\nint x = 1;")]
    [InlineData("<!-- lumyte:run -->\n```python\nx=1\n```")]
    [InlineData("<!-- lumyte:run -->\n```csharp\n\n```")]
    [InlineData("<!-- lumyte:run -->\ntext")]
    [InlineData("<!-- lumyte:rnu -->")]
    [InlineData("  <!-- lumyte:run -->")]
    [InlineData("<!-- lumyte:example id=a -->\n```csharp\nint x = 1;\n```\n<!-- lumyte:example id=a -->")]
    public void InvalidDocumentsHaveLocatedDiagnostics(string document)
    {
        (GeneratorDriverRunResult Run, Compilation Compilation) result = Generate(document);
        Diagnostic diagnostic = Assert.Single(result.Run.Diagnostics);
        Assert.Equal("LMDOC001", diagnostic.Id);
        Assert.Equal(Path, diagnostic.Location.GetLineSpan().Path);
        Assert.Empty(result.Run.GeneratedTrees);
    }

    /// <summary>Example-looking text inside an ordinary fence must never run.</summary>
    [Fact]
    public void OuterFenceAndUnmarkedCodeAreIgnored()
    {
        const string Prefix = "````markdown\n<!-- lumyte:example id=ignored -->\n```csharp\nbroken code\n```\n````\n```csharp\nalso broken\n```\n";
        (GeneratorDriverRunResult Run, Compilation Compilation) result = Generate(Prefix + Block);
        Assert.Empty(result.Run.Diagnostics);
        string source = Assert.Single(result.Run.GeneratedTrees).ToString();
        Assert.DoesNotContain("broken", source, StringComparison.Ordinal);
        Assert.DoesNotContain(result.Compilation.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    /// <summary>C# diagnostics preserve the document path and original source line.</summary>
    [Fact]
    public void CompilerDiagnosticsMapToMarkdown()
    {
        const string Document = "# Title\n\n<!-- lumyte:run -->\n```csharp\nDoesNotExist();\n```";
        Compilation compilation = Generate(Document).Compilation;
        Diagnostic diagnostic = Assert.Single(compilation.GetDiagnostics(), value => value.Id == "CS0103");
        FileLinePositionSpan mapped = diagnostic.Location.GetMappedLineSpan();
        Assert.Equal(Path, mapped.Path);
        Assert.Equal(4, mapped.StartLinePosition.Line);
    }

    /// <summary>Continuation fences preserve a shared scope without executing explanatory code.</summary>
    /// <returns>The asynchronous test execution.</returns>
    [Fact]
    public async Task ContinuationBlocksShareScopeAsync()
    {
        const string Document = "<!-- lumyte:run -->\r\n~~~csharp\r\nusing Alias = System.InvalidOperationException;\r\nint value = 4;\r\nif (value == 4)\r\n{\r\n~~~\r\nText\r\n<!-- lumyte:run -->\r\n```csharp\r\nif (value != 4) throw new Alias();\r\n}\r\n```";
        Assembly assembly = Emit(Generate(Document).Compilation);
        Type type = Assert.Single(assembly.GetExportedTypes());
        await (Task)type.GetMethod("RunAsync")!.Invoke(null, null)!;
    }

    /// <summary>Invalid imports map back to the original document, not just its method body.</summary>
    [Fact]
    public void UsingDiagnosticsMapToMarkdown()
    {
        const string Document = "# Title\n<!-- lumyte:run -->\n```csharp\nusing MissingNamespace;\nint value = 1;\n```";
        Diagnostic diagnostic = Assert.Single(Generate(Document).Compilation.GetDiagnostics(), value => value.Id == "CS0246");
        Assert.Equal(Path, diagnostic.Location.GetMappedLineSpan().Path);
        Assert.Equal(3, diagnostic.Location.GetMappedLineSpan().StartLinePosition.Line);
    }

    /// <summary>Unknown modes are rejected instead of silently generating zero tests.</summary>
    [Fact]
    public void UnknownModeFails() => Assert.Equal("LMDOC002", Assert.Single(Generate(Block, "Unknown").Run.Diagnostics).Id);

    /// <summary>A changed AdditionalFile updates generated code with the same generator driver.</summary>
    [Fact]
    public void MarkdownEditsUpdateGeneration()
    {
        var original = new Markdown(Path, Block);
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            generators: [new DocumentationGenerator().AsSourceGenerator()],
            additionalTexts: [original],
            optionsProvider: new Options("Examples", false, false));
        driver = driver.RunGenerators(CreateCompilation());
        Assert.Contains("value = 1", Assert.Single(driver.GetRunResult().GeneratedTrees).ToString(), StringComparison.Ordinal);
        driver = driver.ReplaceAdditionalText(original, new Markdown(Path, Block.Replace("value = 1", "value = 2", StringComparison.Ordinal)));
        driver = driver.RunGenerators(CreateCompilation());
        Assert.Contains("value = 2", Assert.Single(driver.GetRunResult().GeneratedTrees).ToString(), StringComparison.Ordinal);
    }

    /// <summary>Factories remain independent of scenario assertions for both host kinds.</summary>
    /// <param name="kind">The executable host kind.</param>
    /// <param name="exampleType">The corresponding model type.</param>
    /// <param name="catalogName">The reflection-free factory catalog.</param>
    /// <returns>The asynchronous test execution.</returns>
    [Theory]
    [InlineData("drawing2d", "DrawingExample2D", "DrawingExampleCatalog")]
    [InlineData("signals", "SignalPreview", "SignalPreviewCatalog")]
    public async Task InteractiveFactoriesAndScenariosAreSeparateAsync(string kind, string exampleType, string catalogName)
    {
        string document = "<!-- lumyte:example id=shape kind=" + kind + " -->\n```csharp\n" + (kind == "signals" ? "int count = 0; preview.ToString();" : "return new " + exampleType + "();") + "\n```\n<!-- lumyte:verify -->\n```csharp\n" + (kind == "signals" ? "count++; if (count != 1) throw new System.Exception();\n" : string.Empty) + "throw new System.InvalidOperationException(\"scenario only\");\n```";
        string stub = "namespace Lumyte.Documentation.Examples; public sealed class " + exampleType + " : System.IDisposable { public static int Disposed; public void Dispose() { Disposed++; } }";
        (GeneratorDriverRunResult Run, Compilation Compilation) result = Generate(document);
        Assert.Empty(result.Run.Diagnostics);
        Assembly assembly = Emit(result.Compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText(stub)));
        Type catalog = assembly.GetType("Lumyte.Documentation.Examples." + catalogName)!;
        object? instance = catalog.GetMethod("Create")!.Invoke(null, ["features/example.md#shape"]);
        Assert.NotNull(instance);
        ((IDisposable)instance).Dispose();
        Type generated = Assert.Single(assembly.GetExportedTypes(), type => type.GetMethod("RunAsync") is not null);
        var task = (Task)generated.GetMethod("RunAsync")!.Invoke(null, null)!;
        await Assert.ThrowsAsync<InvalidOperationException>(() => task);
        Assert.Equal(2, assembly.GetType("Lumyte.Documentation.Examples." + exampleType)!.GetField("Disposed")!.GetValue(null));
    }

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
