using Lumyte.Documentation.Examples;
using Lumyte.Signals;
using Xunit;

namespace Lumyte.Documentation.Tests.Signals;

/// <summary>Guards independent model ownership and the graphics-free host boundary.</summary>
public sealed class SignalHostTests
{
    /// <summary>Factories isolate values; recreating one does not mutate another.</summary>
    [Fact]
    public void FactoriesAreIndependent()
    {
        using SignalPreview first = SignalPreviewCatalog.Create("features/signals/getting-started.md#counter");
        using SignalPreview second = SignalPreviewCatalog.Create("features/signals/getting-started.md#counter");
        first.Invoke("+1");
        Assert.Equal("1", first.Values["count"]);
        Assert.Equal("0", second.Values["count"]);
    }

    /// <summary>Cleanup is idempotent and disposed models reject further input.</summary>
    [Fact]
    public void DisposalRevokesTheModel()
    {
        var count = Signal.Create(0);
        int observations = 0;
        using var example = new SignalPreview();
        example.Own(Signal.Effect(() =>
        {
            _ = count.Value;
            observations++;
        }));
        example.Dispose();
        example.Dispose();
        count.Value++;
        Assert.Equal(1, observations);
        Assert.Throws<ObjectDisposedException>(() => example.Invoke("missing"));
        Assert.Throws<ObjectDisposedException>(() => example.Values);
    }

    /// <summary>Signals examples cannot accidentally pull xUnit or Drawing2D into the Wasm host.</summary>
    [Fact]
    public void ExamplesHaveNoGraphicsOrXunitDependency()
    {
        Assert.DoesNotContain(typeof(SignalPreview).Assembly.GetReferencedAssemblies(), reference =>
            reference.Name!.StartsWith("Lumyte.Graphics", StringComparison.Ordinal) || reference.Name.StartsWith("xunit", StringComparison.OrdinalIgnoreCase));
    }
}
