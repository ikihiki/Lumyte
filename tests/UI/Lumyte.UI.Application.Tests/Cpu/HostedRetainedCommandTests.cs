using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Lumyte.Tests;
using Lumyte.UI.Charts;
using Lumyte.UI.Windowing;
using Xunit;
using static Lumyte.UI.CoreCompose;

namespace Lumyte.UI.Application.Tests;

/// <summary>Compares hosted retained output with ordinary 2D recording without preparing GPU work.</summary>
public sealed partial class HostedRetainedCommandTests
{
    /// <summary>Checks reuse, translucent overlap, clip, DPI, placement, visibility and generation rebuild.</summary>
    /// <returns>The asynchronous CPU drawing verification.</returns>
    [Fact]
    public async Task HostedRetainedMatchesDirectCommandsAsync()
    {
        using var surface = new UiSurface(Panel()[Rectangle(width: 14, height: 12, fill: new SRgba<float>(1, 0, 0, 1)), Rectangle(width: 9, height: 18, fill: new SRgba<float>(0, 0, 1, 0.5f))]);
        using var overlay = new UiSurface(Rectangle(fill: new SRgba<float>(0, 1, 0, 0.5f)));
        surface.SetViewport(new(20, 20));
        overlay.SetViewport(new(10, 10));
        var state = new UiWindowSourceSnapshot(1, null, new(64, 48), Vector2.One, true, true, false, Guid.NewGuid());
        var source = new UiHostedDrawingSource(() => state);
        var view = new UiWindowPresentationView(new(source.SourceId, 1), source.SourceId, UiWindowRole.Normal, new(2, 3, 20, 20), new(0, 0, 40, 30), new(1.5f, 1.5f), 1, true);
        UiWindowPresentationView top = view with { Window = new(source.SourceId, 2), BoundsInPresentation = new(5, 6, 10, 10), StackingOrder = 1 };
        await using IUiWindowPresentation one = await source.PreparePresentationAsync(view, surface, default);
        await using IUiWindowPresentation two = await source.PreparePresentationAsync(top, overlay, default);
        for (int frame = 0; frame < 8; frame++)
        {
            if (frame == 2)
            {
                surface.Rebuild(Panel(clipToBounds: true)[Rectangle(width: 12, height: 9, fill: new SRgba<float>(0, 0, 1, 1))]);
                view = view with { BoundsInPresentation = new(7, 4, 20, 20), ClipInPresentation = new(9, 1, 12, 16), Scale = new(2, 1.5f) };
                one.Update(view);
            }

            if (frame == 3)
            {
                var line = new ChartSeries("line", "Line", new ChartPoint[] { new(0, 5), new(10, 5) }, new(0, 0, 1, 1));
                surface.Rebuild(Lumyte.UI.Charts.Compose.LineChart(viewport: new ChartViewport(0, 10, 0, 10), series: new[] { line }, strokeWidth: 2));
            }

            if (frame == 4)
            {
                var outside = new ChartSeries("line", "Line", new ChartPoint[] { new(0, 10.5), new(10, 10.5) }, new(0, 0, 1, 1));
                surface.Rebuild(Lumyte.UI.Charts.Compose.LineChart(viewport: new ChartViewport(0, 10, 0, 10), series: new[] { outside }, strokeWidth: 4));
            }

            if (frame == 5)
            {
                var points = new ChartSeries("points", "Points", new ChartPoint[] { new(0, 0), new(5, 5), new(10.5, 10) }, new(1, 0, 0, 0.5f));
                surface.Rebuild(Lumyte.UI.Charts.Compose.ChartScale(viewport: new ChartViewport(0, 10, 0, 10))[
                    Lumyte.UI.Charts.Compose.LinePlot(series: new[] { points }, strokeWidth: 2),
                    Lumyte.UI.Charts.Compose.ScatterPlot(series: new[] { points }, markerSize: 4)]);
            }

            if (frame == 6)
            {
                var labels = new ChartPixelLabels();
                var points = new ChartSeries("points", "Points", new ChartPoint[] { new(0, 0), new(5, 5), new(10, 10) }, new(0, 0, 1, 1));
                surface.Rebuild(Lumyte.UI.Charts.Compose.LineChart(
                    viewport: new ChartViewport(0, 10, 0, 10),
                    series: new[] { points },
                    axes: new ChartAxes(labels),
                    legend: new ChartLegendOptions(labels)));
                view = view with { BoundsInPresentation = new(2, 3, 40, 30), ClipInPresentation = new(0, 0, 64, 48), Scale = Vector2.One };
                one.Update(view);
                top = top with { IsVisible = false };
            }

            if (frame == 7)
            {
                var labels = new ChartPixelLabels();
                var points = new ChartSeries("points", "Points", new ChartPoint[] { new(0, 0), new(5, 5), new(10, 10) }, new(0, 0, 1, 1));
                surface.Rebuild(Lumyte.UI.Charts.Compose.LineChart(
                    viewport: new ChartViewport(0, 10, 0, 10),
                    series: new[] { points },
                    axes: new ChartAxes(labels),
                    legend: new ChartLegendOptions(labels),
                    inspection: new ChartInspection(labels)));
                view = view with { BoundsInPresentation = new(2, 3, 60, 40), ClipInPresentation = new(0, 0, 64, 48), Scale = Vector2.One };
                one.Update(view);
                surface.SetViewport(new(60, 40));
                surface.UpdateLayout();
                surface.Dispatch(new UiPointerInput(10, UiPointerPhase.Move, new(35, 9)));
                Assert.NotNull(Assert.IsType<LineChartElement>(surface.RootElement).Selection);
            }

            top = top with { IsVisible = frame != 3 && frame != 6 && frame != 7 };
            two.Update(top);
            using DrawingSnapshot2D scene = source.RecordRetainedFrame(frame == 4 ? 1ul : 0ul);
            source.CompleteFrame();
            if (frame == 7)
            {
                Assert.NotNull(Assert.IsType<LineChartElement>(surface.RootElement).Selection);
            }

            var canvas = new Fake2D();
            canvas.Begin();
            Record(surface, view);
            if (top.IsVisible)
            {
                Record(overlay, top);
            }

            DrawList2D direct = canvas.End();
            var retained = new Fake2D();
            retained.Begin();
            foreach (DrawingSceneEntry2D entry in ((IDrawingSceneSource2D)scene).Entries)
            {
                if (!entry.Visible)
                {
                    continue;
                }

                retained.Save();
                foreach (DrawingSceneClip2D clip in entry.Clips)
                {
                    var path = new PathBuilder2D();
                    foreach (PathSegment2D segment in clip.Path.Segments)
                    {
                        if (segment.Verb == PathVerb2D.Move)
                        {
                            path.MoveTo(Vector2.Transform(segment.P0, clip.Transform));
                        }
                        else if (segment.Verb == PathVerb2D.Line)
                        {
                            path.LineTo(Vector2.Transform(segment.P0, clip.Transform));
                        }
                        else if (segment.Verb == PathVerb2D.Close)
                        {
                            path.Close();
                        }
                        else
                        {
                            throw new InvalidOperationException("Hosted clips must be polygonal.");
                        }
                    }

                    retained.ClipPath(path.Build(), clip.Rule);
                }

                retained.ConcatTransform(entry.Transform);
                retained.Replay(entry.Content);
                retained.Restore();
            }

            DrawList2D actual = retained.End();
            Assert.Equal(direct.ObservedCommands().Count, actual.ObservedCommands().Count);
            for (int index = 0; index < direct.ObservedCommands().Count; index++)
            {
                Assert.Equal(Fake2D.Describe(direct.ObservedCommands()[index], true), Fake2D.Describe(actual.ObservedCommands()[index], true));
            }

            void Record(UiSurface content, UiWindowPresentationView placement)
            {
                canvas.Save();
                canvas.Scale(placement.Scale);
                canvas.ClipRect(placement.ClipInPresentation);
                canvas.Translate(new(placement.BoundsInPresentation.X, placement.BoundsInPresentation.Y));
                content.Record(canvas);
                canvas.Restore();
            }
        }
    }
}
