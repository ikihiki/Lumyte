using Microsoft.CodeAnalysis;
using Xunit;

namespace Lumyte.Composition.Tests;

/// <summary>Verifies opt-in canonical operation namespaces without forwarding duplicates.</summary>
public sealed partial class GeneratorTests
{
    /// <summary>Slots remain typed and callable when operations live outside the declaration namespace.</summary>
    [Fact]
    public void OperationsCanUseAnExplicitNamespace()
    {
        const string Source = "using Lumyte.Composition; using Consumer; namespace Library { public static partial class Compose { public static partial class Definitions { [Composable(ExtensionsNamespace = \"Consumer\")] public partial class Item<T> where T : notnull { [ComposeSlot] private static void Header(Item<T> target, T[] children) { } } } } } namespace Application { public class Usage { public object Build() => Library.Compose.Item<int>()[Library.Compose.ItemFactory<int>().Header()[1, 2]]; } }";
        GeneratorDriverRunResult result = Run(Source, out Compilation output);
        Assert.Empty(result.Diagnostics);
        Assert.DoesNotContain(output.GetDiagnostics(), diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning);
        Assert.Contains(result.GeneratedTrees, tree => tree.ToString().Contains("namespace Consumer;", StringComparison.Ordinal));
        Assert.Equal(2, result.GeneratedTrees.Length);
    }

    /// <summary>Invalid operation namespaces fail with the ordinary declaration diagnostic.</summary>
    /// <param name="name">The invalid namespace.</param>
    [Theory]
    [InlineData("")]
    [InlineData("Bad..Name")]
    [InlineData("class")]
    public void InvalidOperationNamespaceIsDiagnosed(string name)
    {
        string source = "using Lumyte.Composition; public static partial class Compose { public static partial class Definitions { [Composable(ExtensionsNamespace = \"" + name + "\")] public partial class Item { [ComposeSlot] private static void Header(Item target, int[] children) { } } } }";
        GeneratorDriverRunResult result = Run(source, out _);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Id == "LYC001");
        Assert.Empty(result.GeneratedTrees);
    }
}
