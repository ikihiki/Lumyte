using System.Numerics;
using Xunit;
using static Lumyte.UI.CoreCompose;

namespace Lumyte.UI.Tests;

/// <summary>Tests one-way layout, generated parameters and transactional geometry publication.</summary>
public sealed partial class LayoutTests
{
    /// <summary>Tests that sequential worker updates and layout do not introduce thread affinity.</summary>
    /// <returns>A task representing sequential layout across worker tasks.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task LayoutCanMoveAcrossThreadsSequentiallyAsync()
    {
        var leaf = new Leaf(new(10, 10));
        CoreCompose.Definitions.Panel root = Panel()[leaf];
        using var surface = new UiSurface(root);
        await Task.Run(() =>
        {
            surface.SetViewport(new(100, 100));
            surface.UpdateLayout();
        });
        leaf.UpdatePreferredSize(new(10, 30));
        await Task.Run(surface.UpdateLayout);
        Assert.Equal(new Vector2(10, 30), leaf.Runtime.Size);
    }
}
