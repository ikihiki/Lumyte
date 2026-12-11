using Lumyte.Documentation.Examples;
using Xunit;

namespace Lumyte.Documentation.Tests.Signals;

/// <summary>Guards independent model ownership and the graphics-free host boundary.</summary>
public sealed class SignalHostTests
{
    /// <summary>Factories isolate values; recreating one does not mutate another.</summary>
    [Fact]
    public void FactoriesAreIndependent()
    {
        using SignalExample first = SignalExampleCatalog.Create("features/signals/getting-started.md#counter");
        using SignalExample second = SignalExampleCatalog.Create("features/signals/getting-started.md#counter");
        first.Invoke("increment");
        Assert.Equal("1", first.Values["count"]);
        Assert.Equal("0", second.Values["count"]);
    }

    /// <summary>Cleanup is idempotent and disposed models reject further input.</summary>
    [Fact]
    public void DisposalRevokesTheModel()
    {
        int disposed = 0;
        using var example = new SignalExample(() => new Dictionary<string, string>(), [], dispose: () => disposed++);
        example.Dispose();
        example.Dispose();
        Assert.Equal(1, disposed);
        Assert.Throws<ObjectDisposedException>(() => example.Invoke("missing"));
        Assert.Throws<ObjectDisposedException>(() => example.Values);
    }

    /// <summary>Signals examples cannot accidentally pull xUnit or Drawing2D into the Wasm host.</summary>
    [Fact]
    public void ExamplesHaveNoGraphicsOrXunitDependency()
    {
        Assert.DoesNotContain(typeof(SignalExample).Assembly.GetReferencedAssemblies(), reference =>
            reference.Name!.StartsWith("Lumyte.Graphics", StringComparison.Ordinal) || reference.Name.StartsWith("xunit", StringComparison.OrdinalIgnoreCase));
    }
}
