using System.Reflection;
using Xunit;

namespace Lumyte.Documentation.Tests;

/// <summary>Checks that interactive hosts can consume examples without the test framework.</summary>
public sealed partial class HostBoundaryTests
{
    /// <summary>The shared example assembly contains executable examples but no xUnit dependency.</summary>
    [Fact]
    public void ExamplesDoNotDependOnXunit()
    {
        var examples = Assembly.Load("Lumyte.Documentation.Runner");
        Assert.NotEmpty(examples.GetExportedTypes());
        Assert.DoesNotContain(examples.GetReferencedAssemblies(), reference => reference.Name!.StartsWith("xunit", StringComparison.OrdinalIgnoreCase));
    }
}
