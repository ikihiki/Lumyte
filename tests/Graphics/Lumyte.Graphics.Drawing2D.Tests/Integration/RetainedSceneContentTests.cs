using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks immutable command pages and sharing boundaries.</summary>
public sealed partial class RetainedSceneContentTests
{
    /// <summary>Checks concurrent readers observe one published immutable layout.</summary>
    [Trait("Execution", "Integration")]
    [Fact]
    public void ConcurrentReadersSharePublishedPages()
    {
        DrawList2D recording = Record(137);
        DrawingContentPages2D[] layouts = Enumerable.Range(0, 64).AsParallel().Select(_ => recording.RetainedPages).ToArray();
        Assert.All(layouts, layout => Assert.Same(layouts[0], layout));
        Assert.Equal(3, layouts[0].PageCount);
    }
}
