using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Lumyte.UI.Application.Headless;
using Xunit;
using static Lumyte.UI.CoreCompose;

namespace Lumyte.UI.Application.Tests;

/// <summary>Checks actual compositor image leases and retiring budget accounting at GPU boundaries.</summary>
public sealed partial class VisualResourceTests
{
    /// <summary>Checks a failed GPU wait keeps image storage and its budget charged after visual completion.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Fact]
    public async Task ImageAndBudgetSurviveOwnerReleaseAndFailedGpuWaitAsync()
    {
        var budget = new UiVisualBudget(new() { MaximumActiveTransitions = 1, MaximumSnapshotPixels = 100, MaximumSnapshotBytes = 800 });
        using IDisposable active = Assert.IsAssignableFrom<IDisposable>(budget.BeginTransition());
        Assert.Null(budget.BeginTransition());
        var texture = new Texture();
        var view = new View(texture);
        var image = new UiVisualSnapshot(texture, view, Assert.IsAssignableFrom<IDisposable>(budget.Reserve(10, 10)));
        var frame = new UiHostPresenter.Frame(Guid.NewGuid()) { Submission = new Submission() };
        frame.Own(image.Retain());
        image.Dispose();
        image.Dispose();
        Assert.False(image.Released.IsCompleted);
        Assert.Null(budget.Reserve(1, 1));
        await Assert.ThrowsAsync<ArithmeticException>(() => frame.DrainAsync().AsTask());
        Assert.Equal(0, texture.Disposals);
        Assert.Throws<InvalidOperationException>(frame.Dispose);
        active.Dispose();
        using IDisposable replacement = Assert.IsAssignableFrom<IDisposable>(budget.BeginTransition());
        Assert.Null(budget.Reserve(1, 1));
        await frame.DrainAsync();
        frame.Dispose();
        await image.Released;
        Assert.Equal(1, view.Disposals);
        Assert.Equal(1, texture.Disposals);
        using IDisposable pixels = Assert.IsAssignableFrom<IDisposable>(budget.Reserve(10, 10));
        Assert.Throws<ObjectDisposedException>(() => image.Retain());
    }

    /// <summary>Checks configured byte limits independently of the pixel count.</summary>
    [Fact]
    public void AggregatePixelAndByteBudgetsIncludeAllEndpoints()
    {
        var budget = new UiVisualBudget(new() { MaximumSnapshotPixels = 100, MaximumSnapshotBytes = 400 });
        using IDisposable first = Assert.IsAssignableFrom<IDisposable>(budget.Reserve(5, 5));
        using IDisposable second = Assert.IsAssignableFrom<IDisposable>(budget.Reserve(5, 5));
        Assert.Null(budget.Reserve(1, 1));
        Assert.Null(budget.Reserve(uint.MaxValue, uint.MaxValue));
        first.Dispose();
        using IDisposable next = Assert.IsAssignableFrom<IDisposable>(budget.Reserve(5, 5));
    }

    /// <summary>Checks a transparent isolated layer never inspects or borrows its image.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Fact]
    public async Task ZeroOpacityDoesNotInspectOrBorrowTheImageAsync()
    {
        await using UiApplication application = UiApplication.CreateBuilder().UseHeadless().UseRoot(_ => Panel()).Build();
        using var surface = new UiSurface(Panel());
        var coordinator = new UiVisualCoordinator(application, surface, static () => null);
        var budget = new UiVisualBudget(new());
        var texture = new Texture();
        using var image = new UiVisualSnapshot(texture, new View(texture), Assert.IsAssignableFrom<IDisposable>(budget.Reserve(10, 10)));
        var canvas = new Canvas2D();
        canvas.Begin();
        coordinator.Draw(canvas, image, new(0, 0, 10, 10), new() { Opacity = 0 });
        _ = canvas.End();
        Assert.Empty(coordinator.Recorded);
    }

    /// <summary>Checks C1 capture equivalence includes separator configuration and common modifiers.</summary>
    /// <param name="change">The changed field.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void C1CaptureReuseRejectsChangedVisualConfiguration(int change)
    {
        Lumyte.UI.CoreCompose.Definitions.SizedBox Create(bool changed) => SizedBox(width: 20, height: 20, with: [Border.Stroke(changed && change == 3 ? new(0, 1, 0, 1) : new(1, 0, 0, 1), 1)])[Separator(color: changed && change == 0 ? new SRgba<float>(0, 1, 0, 1) : new SRgba<float>(1, 0, 0, 1), thickness: changed && change == 1 ? 2 : 1, orientation: changed && change == 2 ? UiOrientation.Vertical : UiOrientation.Horizontal)];
        using var before = new UiSurface(Create(false));
        using var same = new UiSurface(Create(false));
        using var changed = new UiSurface(Create(true));
        foreach (UiSurface surface in new[] { before, same, changed })
        {
            surface.SetViewport(new(20, 20));
            surface.UpdateLayout();
        }

        Assert.True(before.RootElement.HasEquivalentVisualContent(same.RootElement));
        Assert.False(before.RootElement.HasEquivalentVisualContent(changed.RootElement));
        ulong revision = before.RootElement.VisualRevision;
        before.Rebuild(Create(true));
        before.UpdateLayout();
        Assert.True(before.RootElement.VisualRevision > revision);
    }

    /// <summary>Checks isolated capture reuse compares intermediate layers, not only body bounds.</summary>
    [Fact]
    public void C1CaptureEquivalenceIncludesLayerOnlyGeometry()
    {
        Lumyte.UI.CoreCompose.Definitions.SizedBox Create() => SizedBox(width: 10, height: 8, with: [Align.At(0, 0), Border.Stroke(new(1, 0, 0, 1), 2), Align.At(0, 0)]);
        using var first = new UiSurface(Create());
        using var second = new UiSurface(Create());
        first.SetViewport(new(100, 80));
        second.SetViewport(new(120, 90));
        first.UpdateLayout();
        second.UpdateLayout();
        Assert.Equal(first.RootElement.ContentBounds, second.RootElement.ContentBounds);
        Assert.False(first.RootElement.HasEquivalentVisualContent(second.RootElement));
    }

    /// <summary>Checks the differently sized shared rectangles in the Browser same-content scene reuse live content.</summary>
    [Fact]
    public void SharedRectangleResizeWithoutModifiersReusesVisualContent()
    {
        var key = new UiSharedElementKey("photo");
        var color = new SRgba<float>(1, 0, 0, 0.5f);
        using var before = new UiSurface(Panel(width: 180, height: 40)[Rectangle(width: 40, height: 40, fill: new SRgba<float>(0, 1, 0, 1)), Rectangle(width: 40, height: 40, fill: color, sharedElementKey: key)]);
        using var after = new UiSurface(Stack(orientation: UiOrientation.Horizontal, height: 40)[Rectangle(width: 100, height: 40, fill: new SRgba<float>(1, 1, 1, 1)), Rectangle(width: 80, height: 40, fill: color, sharedElementKey: key)]);
        foreach (UiSurface surface in new[] { before, after })
        {
            surface.SetViewport(new(240, 180));
            surface.UpdateLayout();
        }

        UiElement previous = before.FindSharedElement(key)!;
        UiElement next = after.FindSharedElement(key)!;
        Assert.NotEqual(previous.Bounds, next.Bounds);
        Assert.NotEqual(previous.ContentBounds, next.ContentBounds);
        Assert.True(next.HasEquivalentVisualContent(previous));
        Assert.True(previous.HasEquivalentVisualContent(next));
    }

    /// <summary>Checks identical modifier configuration cannot hide changed body or intermediate geometry.</summary>
    /// <param name="border">Whether the modifier paints a border rather than applying padding.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SharedRectangleResizeWithModifiersRejectsChangedGeometry(bool border)
    {
        Action<Lumyte.UI.Widget>[] modifiers = border ? [Border.Stroke(new(1, 0, 0, 1), 2)] : [Padding.All(2)];
        using var before = new UiSurface(Rectangle(fill: new SRgba<float>(1, 0, 0, 0.5f), with: modifiers));
        using var after = new UiSurface(Rectangle(fill: new SRgba<float>(1, 0, 0, 0.5f), with: modifiers));
        before.SetViewport(new(40, 40));
        after.SetViewport(new(80, 40));
        before.UpdateLayout();
        after.UpdateLayout();
        Assert.NotEqual(before.RootElement.ContentBounds, after.RootElement.ContentBounds);
        Assert.False(after.RootElement.HasEquivalentVisualContent(before.RootElement));
    }
}
