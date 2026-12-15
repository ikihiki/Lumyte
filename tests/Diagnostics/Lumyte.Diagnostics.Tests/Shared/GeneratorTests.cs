using Lumyte.Diagnostics.Generators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Lumyte.Diagnostics.Tests;

/// <summary>Checks actual generator diagnostics and emitted compilations.</summary>
public sealed partial class GeneratorTests
{
    private static (GeneratorDriverRunResult Run, Compilation Output) Run(string source)
    {
        string[] paths = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator);
        IEnumerable<MetadataReference> references = paths.Append(typeof(DiagnosticOperationAttribute).Assembly.Location)
            .Distinct(StringComparer.Ordinal).Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create(
            "GeneratorProbe",
            [CSharpSyntaxTree.ParseText(source)],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new OperationGenerator().AsSourceGenerator());
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out Compilation output, out _);
        return (driver.GetRunResult(), output);
    }

    private struct StringWriter : IDiagnosticValueWriter
    {
        public string? Value { get; private set; }

        public void Write(string name, bool value) => throw new NotSupportedException();

        public void Write(string name, long value) => throw new NotSupportedException();

        public void Write(string name, double value) => throw new NotSupportedException();

        public void Write(string name, string value) => Value = value;
    }
}
