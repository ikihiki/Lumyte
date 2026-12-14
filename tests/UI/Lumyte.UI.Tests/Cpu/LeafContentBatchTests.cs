using Lumyte.Animation;
using Lumyte.Core.Time;
using Lumyte.Signals;
using Xunit;
using static Lumyte.UI.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

namespace Lumyte.UI.Tests;

/// <summary>Checks instance-owned content can leave the leaf update path without repeating preparation.</summary>
public sealed partial class LeafContentBatchTests
{
    /// <summary>Checks a newly created content slot is built once and published with surrounding leaves.</summary>
    [Fact]
    public void FirstContentBuildIsReusedByTheGeneralPlan()
    {
        var width = Signal.Create<float?>(10);
        var key = new UiContextKey<string>();
        Widget content = Provide(key, "inherited", new ContentLeaf(width, contextKey: key));
        using var surface = new UiSurface(Panel()[Rectangle(width: width), content, Rectangle(width: width)]);
        ContentElement element = Assert.IsType<ContentElement>(surface.RootElement.Children[1]);
        Assert.Equal(1, element.Builds);
        Assert.Empty(element.Children);
        width.Value = 20;
        surface.UpdateTree();
        Assert.Same(element, surface.RootElement.Children[1]);
        Assert.Equal(2, element.Builds);
        Assert.Equal("inherited", Assert.Single(element.Children).Widget.AutomationName);
        Assert.All(surface.RootElement.Children, child => Assert.Equal(20, child.Widget.Width));
        Assert.Equal(20, element.Children[0].Widget.Width);
        width.Value = 30;
        surface.UpdateTree();
        Assert.Equal(3, element.Builds);
        Assert.Equal(30, Assert.Single(element.Children).Widget.Width);
    }

    /// <summary>Checks a failed content preparation releases a newly connected animation producer.</summary>
    [Fact]
    public void ThrowingContentReleasesPreparedAnimationConnection()
    {
        var replace = Signal.Create(false);
        var target = Signal.Create<float?>(20);
        UiAnimated<float?> animated = Animate(target, Duration.FromSeconds(1), UiAnimationInterpolators.Nullable(AnimationInterpolators.Float));
        using var surface = new UiSurface(Compute(() => new ContentLeaf(replace.Value ? animated : UiArgument<float?>.Constant(10), fail: replace.Value)));
        Widget previous = surface.Root;
        replace.Value = true;
        Assert.Throws<UiStateUpdateException>(surface.UpdateTree);
        Assert.Same(previous, surface.Root);
        Assert.False(((IUiAnimationProjection)animated).Producer.IsConnected);
    }
}
