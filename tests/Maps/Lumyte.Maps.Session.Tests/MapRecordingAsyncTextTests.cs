using System.Numerics;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks map placeholders and retained zoom transitions with delayed text assets.</summary>
public sealed partial class MapRecordingTests
{
    /// <summary>Progressive labels use icons, while complete viewports publish the prepared text together.</summary>
    /// <returns>The asynchronous map publication assertions.</returns>
    /// <param name="requireComplete">Whether the viewport waits for all required assets.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SceneTextWaitsWithoutRecordingColdGlyphPathsAsync(bool requireComplete)
    {
        var builder = new PathBuilder2D();
        builder.MoveTo(new(0, 0));
        builder.LineTo(new(8, 0));
        builder.LineTo(new(8, 8));
        builder.LineTo(new(0, 8));
        builder.Close();
        Path2D path = builder.Build();
        var shape = new GlyphShape2D(path);
        var source = new SceneUnicodeSource(shape);
        var paint = PaintGraph2D.Solid(new(1, 1, 1, 1));
        var placement = new GlyphPlacement2D(shape, Matrix3x2.Identity) { Unicode = new(source, 65) };
        var layout = TextLayout2D.FromDrawings("東京", new(0, 0, 8, 8), new(0, 0, 8, 8), 1, [new TextGeometry2D(path, paint) { Glyph = placement }]);
        var style = new MapStyle("recording", "async-labels", new(0, 0, 0, 1), [new("water", new(0, 0, 1, 1)), MapStyleLayer.Labels("poi", new(new Dictionary<string, TextLayout2D> { ["東京"] = layout }))]);
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("async-labels", new Source(), [new Stage(false)], memory, new Runtime());
        await using var map = new MapSession(manager, new Tiles(0, 2), style, new(), [new(0, 0, 0)]);
        map.SetViewport(new(128, 128));
        using var device = new CpuGraphicsDevice();
        await using var text = new TextDrawingContext2D(device, new() { MaxCellSize = 32 });
        using var drawing = new MapDrawingScene2D(map) { TextContext = text, RequireCompleteViewport = requireComplete };
        if (requireComplete)
        {
            drawing.Update();
            Assert.False(drawing.IsMapPresentationReady);
            Assert.Empty(drawing.LabelNodes);
        }

        await AdoptCountAsync(map, 1);
        await UpdateSceneAsync(drawing);
        Assert.True(drawing.PendingTextLabels > 0);
        Assert.Equal(!requireComplete, drawing.IsMapPresentationReady);
        if (requireComplete)
        {
            Assert.Empty(drawing.LabelNodes);
        }
        else
        {
            using DrawingSceneReadLease2D read = drawing.Scene.Borrow();
            Assert.All(((IDrawingSceneSource2D)read).Entries.Where(entry => drawing.LabelNodes.Contains(entry.Node)), entry =>
            {
                Assert.Equal(2, entry.Content.Commands.Count);
                Assert.All(entry.Content.Commands, command => Assert.IsType<FillRectCommand2D>(command));
            });
        }

        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await text.GetDrawingAsync(layout.GlyphRun!, cancellationToken: deadline.Token);
        for (int index = 0; index < 10; index++)
        {
            await UpdateSceneAsync(drawing);
            await Task.Delay(1, deadline.Token);
        }

        Assert.Equal(0, drawing.PendingTextLabels);
        Assert.True(drawing.IsMapPresentationReady);
        DrawingNodeId2D[] previous = drawing.LabelNodes.ToArray();
        Assert.NotEmpty(previous);
        drawing.TextPhysicalScale = 2;
        map.SetCamera(map.Camera with { Zoom = .5 });
        await UpdateSceneAsync(drawing);
        Assert.Equal(previous, drawing.LabelNodes);
        Assert.Equal(0, drawing.PendingMapPreparations);
        Assert.False(drawing.IsMapPresentationReady);
        using (DrawingSceneReadLease2D read = drawing.Scene.Borrow())
        {
            Assert.Contains(((IDrawingSceneSource2D)read).Entries, entry => previous.Contains(entry.Node) && entry.Transform.M11 > 1);
        }

        await text.GetDrawingAsync(layout.GlyphRun!, 2, cancellationToken: deadline.Token);
        await UpdateSceneAsync(drawing);
        Assert.DoesNotContain(drawing.LabelNodes, node => previous.Contains(node));
        Assert.True(drawing.IsMapPresentationReady);
        Assert.Equal(0, drawing.PendingTextLabels);
        Assert.Equal(2, text.Statistics.Generations);
    }

    private sealed class SceneUnicodeSource(GlyphShape2D shape) : UnicodeGlyphSource2D
    {
        public override IReadOnlyList<GlyphShape2D?> LoadRange(int firstScalar, int count)
        {
            var result = new GlyphShape2D?[count];
            result[65 - firstScalar] = shape;
            return result;
        }
    }
}
