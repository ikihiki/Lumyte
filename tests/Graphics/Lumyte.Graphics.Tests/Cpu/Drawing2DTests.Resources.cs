using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Provides serial, per-method resource reuse for repeated pixel readbacks.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Resource reuse is lazy, path-specific and begins after each independent fresh boundary.</summary>
    [Fact]
    public void SerialResourcesKeepFirstRenderFreshAndSeparatePaths()
    {
        using var device = new CpuGraphicsDevice();
        Assert.Null(_serialResources.Value);
        using var scope = new SerialDrawingResources(device);
        Assert.Null(scope.Get(device, defaults: true));
        Assert.Null(scope.Get(device, defaults: false));
        DrawingResourceState2D defaults = scope.Get(device, defaults: true)!;
        DrawingResourceState2D reference = scope.Get(device, defaults: false)!;
        Assert.Same(defaults, scope.Get(device, defaults: true));
        Assert.Same(reference, scope.Get(device, defaults: false));
        Assert.NotSame(defaults, reference);
        Assert.NotNull(defaults.Records());
        Assert.Null(reference.Records());
        scope.Dispose();
        Assert.Null(_serialResources.Value);
        Assert.Throws<ObjectDisposedException>(() => scope.Get(device, defaults: true));
    }
}
