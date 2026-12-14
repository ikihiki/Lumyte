using Lumyte.Documentation.Generators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

if (args is not [string inputs, string destination])
{
    Console.Error.WriteLine("Usage: Lumyte.Documentation.Compiler <document-list> <obj-output-directory>");
    return 1;
}

string output = Path.GetFullPath(destination);
Directory.CreateDirectory(output);
Document[] documents = File.ReadAllLines(inputs).Where(value => !string.IsNullOrWhiteSpace(value))
    .Select(value => value.Split('|', 2))
    .Select(value => new Document(Path.GetFullPath(value[0]), value.Length == 2 && value[1] == "true")).ToArray();
GeneratorDriver driver = CSharpGeneratorDriver.Create(
    [new DocumentationGenerator().AsSourceGenerator()],
    documents,
    new CSharpParseOptions(LanguageVersion.Preview),
    new OptionsProvider());
driver = driver.RunGenerators(CSharpCompilation.Create("DocumentationDeclarations"));
GeneratorDriverRunResult result = driver.GetRunResult();
foreach (Diagnostic diagnostic in result.Diagnostics)
{
    Console.Error.WriteLine(diagnostic);
}

if (result.Diagnostics.Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
{
    return 1;
}

var current = new HashSet<string>(StringComparer.Ordinal);
foreach (GeneratedSourceResult source in result.Results.SelectMany(generator => generator.GeneratedSources))
{
    if (!source.HintName.EndsWith(".Declarations.g.cs", StringComparison.Ordinal) || Path.GetFileName(source.HintName) != source.HintName)
    {
        throw new InvalidDataException("The declaration phase produced an unexpected source.");
    }

    string path = Path.Combine(output, source.HintName);
    string content = source.SourceText.ToString();
    if (!File.Exists(path) || File.ReadAllText(path) != content)
    {
        File.WriteAllText(path, content);
    }

    current.Add(path);
}

foreach (string stale in Directory.EnumerateFiles(output, "*.Declarations.g.cs").Where(path => !current.Contains(path)))
{
    File.Delete(stale);
}

return 0;
