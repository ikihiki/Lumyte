using System.Numerics;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Lumyte.Memory;
using Lumyte.Resources;
using Lumyte.Tests;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Command checks for tile-local drawing content.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Warm map content preserves independent direct contract at fractional camera offsets.</summary>
    /// <returns>Fixed 2D command snapshots and ordinary Session ownership checks without a GPU.</returns>
    [Fact]
    public async Task WarmMapContentMatchesDirectTileRecordingAsync()
    {
        using var device = new CpuGraphicsDevice();
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("warm-content", new Source(), [new Stage()], memory, new ContentRuntime());
        var style = new MapStyle("visual", "v1", new(0, 0, 0, 1), [new("water", new(0, 0, 1, .5f)), new("roads", new(1, 0, 0, 1), new StrokeStyle2D { Width = 8 }), new("roads", new(1, 1, 1, 1), new StrokeStyle2D { Width = 4 })]);
        await using var map = new MapSession(manager, new Tiles(), style, new(), [new(1, 0, 0), new(1, 1, 0)]);
        map.SetViewport(new(512, 128));
        map.SetCamera(new(.17578125, 66.51326044311186, 1.125));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (map.PublishedTiles != 2)
        {
            map.Advance();
            await Task.Delay(1, deadline.Token);
        }

        DrawList2D direct = RecordMap();
        while (map.ReadyDrawingContents != 6)
        {
            map.Advance();
            await Task.Delay(1, deadline.Token);
        }

        DrawList2D warm = RecordMap();
        foreach (float dpi in new[] { 1f, 2f })
        {
            await RecordCommandsAsync(device, direct, null, dpi);
            await RecordCommandsAsync(device, warm, null, dpi);
        }

        DrawList2D RecordMap()
        {
            var canvas = new Fake2D();
            canvas.Begin();
            map.Record(canvas);
            return canvas.End();
        }
    }

    /// <summary>Referenced content matches independently recorded geometry through immediate and retained rendering.</summary>
    /// <returns>Fixed 2D command snapshots and ordinary Session ownership checks without a GPU.</returns>
    [Fact]
    public async Task ContentReferencesKeepClipsMetricsAndRetainedPlacementAsync()
    {
        using var device = new CpuGraphicsDevice();
        var builder = new PathBuilder2D();
        builder.MoveTo(new(0, 0));
        builder.LineTo(new(45, 0));
        builder.LineTo(new(45, 30));
        builder.LineTo(new(0, 30));
        builder.Close();
        Path2D path = builder.Build();
        var canvas = new Fake2D();
        canvas.Begin();
        canvas.FillPath(path, new SRgba<float>(0, 0, 1, .5f));
        canvas.DrawLine(new(0, 15), new(45, 15), new SRgba<float>(1, 1, 1, 1), new() { Width = 4, MetricSpace = StrokeMetricSpace2D.ContentParent });
        PrecomputedDrawingContent2D content = DrawingContentCompiler2D.Precompute(canvas.End(), new() { ExpectedMaximumPhysicalScale = 8 });
        foreach (Matrix3x2 placement in new[] { Matrix3x2.CreateScale(2) * Matrix3x2.CreateTranslation(16, 12), Matrix3x2.CreateScale(2, 1.5f) * Matrix3x2.CreateTranslation(120, 12) })
        {
            canvas.Begin();
            canvas.Scale(new(1.25f, .75f));
            canvas.ClipRect(new(20, 5, 190, 100));
            canvas.Save();
            canvas.ConcatTransform(placement);
            canvas.FillPath(path, new SRgba<float>(0, 0, 1, .5f));
            canvas.Restore();
            canvas.DrawLine(Vector2.Transform(new(0, 15), placement), Vector2.Transform(new(45, 15), placement), new SRgba<float>(1, 1, 1, 1), new() { Width = 4 });
            DrawList2D expected = canvas.End();
            canvas.Begin();
            canvas.Scale(new(1.25f, .75f));
            canvas.ClipRect(new(20, 5, 190, 100));
            canvas.DrawContent(content, placement);
            DrawList2D referenced = canvas.End();
            using var scene = new DrawingScene2D();
            scene.Insert(scene.Root, 0, referenced);

            using DrawingSceneReadLease2D borrow = scene.Borrow();
            foreach (float dpi in new[] { 1f, 2f })
            {
                byte[] contract = await RecordCommandsAsync(device, expected, null, dpi);
                await RecordCommandsAsync(device, referenced, null, dpi);
                await RecordCommandsAsync(device, null, borrow, dpi);
            }
        }
    }
}
