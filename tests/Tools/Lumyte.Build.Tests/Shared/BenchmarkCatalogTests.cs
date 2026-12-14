namespace Lumyte.Build.Tests;

/// <summary>Checks Core category selection and argument boundaries without timing thresholds.</summary>
public sealed partial class BenchmarkCatalogTests
{
    private static void AddProject(string root, string name)
    {
        string directory = Path.Combine(root, "benchmarks", "Core", name + ".Benchmark");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, name + ".Benchmark.csproj"), "<Project />");
    }
}
