using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.UI.Charts;
using Lumyte.UI.Windowing;
using Xunit;
using static Lumyte.UI.Charts.Compose;

namespace Lumyte.UI.Application.Tests;

/// <summary>Checks the standard compositor shares local content, not whole direct recordings.</summary>
public sealed partial class HostedRetainedDrawingTests
{
    /// <summary>Hosted chart metadata receives placement once, including analytic camera and fixed clips.</summary>
    /// <returns>The placement verification.</returns>
    [Fact]
    public async Task ChartViewportMetadataFollowsHostedPlacementAsync()
    {
        var series = new ChartSeries("line", "Line", new ChartPoint[] { new(0, 1), new(10, 9) }, new(0, 0, 1, 1));
        using UiSurface surface = Surface(LineChart(viewport: new ChartViewport(0, 10, 0, 10), series: new[] { series }, width: 20, height: 10));
        using UiDrawingScene2D logical = surface.CreateDrawingScene();
        logical.Update();
        using DrawingSnapshot2D localSnapshot = logical.Scene.CaptureSnapshot();
        DrawingSceneEntry2D local = Assert.Single(Entries(localSnapshot), entry => entry.Content.Commands.OfType<DrawLineCommand2D>().Any());
        UiHostedDrawingSource source = Source();
        UiWindowPresentationView first = View(source) with { BoundsInPresentation = new(3, 4, 20, 10), ClipInPresentation = new(5, 5, 12, 8), Scale = new(2, 3) };
        await using IUiWindowPresentation presentation = await source.PreparePresentationAsync(first, surface, default);
        foreach (UiWindowPresentationView view in new[] { first, first with { BoundsInPresentation = new(9, 7, 20, 10), Scale = new(1.5f, 0.5f) } })
        {
            presentation.Update(view);
            using DrawingSnapshot2D snapshot = Frame(source);
            DrawingSceneEntry2D hosted = Assert.Single(Entries(snapshot), entry => entry.Content.Commands.OfType<DrawLineCommand2D>().Any());
            var scale = Matrix3x2.CreateScale(view.Scale);
            Matrix3x2 placement = Matrix3x2.CreateTranslation(view.BoundsInPresentation.X, view.BoundsInPresentation.Y) * scale;
            Assert.Equal(local.Transform * placement, hosted.Transform);
            Assert.Equal(local.CameraTransform!.Value * placement, hosted.CameraTransform!.Value);
            Assert.Equal(local.ViewportTransform!.Value * placement, hosted.ViewportTransform!.Value);
            Assert.Equal(local.LocalGeometryTransform, hosted.LocalGeometryTransform);
            Assert.Equal(local.ViewportBounds, hosted.ViewportBounds);
            Assert.Equal(local.WorldOffset, hosted.WorldOffset);
            Assert.Equal(local.ViewportCamera, hosted.ViewportCamera);
            Assert.Equal(view.ClipInPresentation, hosted.FixedGeometryClips![0].Path.ControlBounds);
            Assert.Equal(scale, hosted.FixedGeometryClips[0].Transform);
            Assert.Equal(local.FixedGeometryClips!.Count + 1, hosted.FixedGeometryClips.Count);
            for (int i = 0; i < local.FixedGeometryClips.Count; i++)
            {
                DrawingSceneClip2D expected = local.FixedGeometryClips[i];
                DrawingSceneClip2D actual = hosted.FixedGeometryClips[i + 1];
                Assert.Equal(expected.Path.Segments, actual.Path.Segments);
                Assert.Equal(expected.Rule, actual.Rule);
                Assert.Equal(expected.Transform * placement, actual.Transform);
            }
        }
    }
}
