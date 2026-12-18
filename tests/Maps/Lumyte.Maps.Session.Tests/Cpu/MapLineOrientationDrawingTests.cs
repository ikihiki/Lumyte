using System.Numerics;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Memory;
using Lumyte.Resources;
using Lumyte.Tests;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Line text orientation uses native prepared outlines without a second map engine.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Vertical paths distinguish tangential glyph centers from complete viewport labels at three DPI scales.</summary>
    /// <returns>Fixed 2D command contracts without shader execution or pixel readback.</returns>
    [Fact]
    public async Task LineTextOrientationCommandsAsync()
    {
        using var device = new CpuGraphicsDevice();
        foreach (string alignment in new[] { "map", "viewport", "viewport-glyph" })
        {
            foreach (int zoom in new[] { 0, 1 })
            {
                var texts = new Dictionary<string, MapLibreTextCatalog> { ["labels"] = new(new Dictionary<string, TextLayout2D> { ["AB"] = RectangleLayout("AB", 2) }, ["Test Font"]) };
                string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"labels\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"symbol-placement\":\"line-center\",\"text-field\":\"AB\",\"text-font\":[\"Test Font\"],\"text-rotation-alignment\":\"" + alignment + "\",\"text-rotate\":[\"step\",[\"zoom\"],0,1,90]},\"paint\":{\"text-color\":\"#00ff00\"}}]}";
                MapStyle imported = MapLibreStyle.Parse(json, "cartographic-gpu", "v1", "osm", null, texts);
                await using var memory = new MemoryManager();
                await using var manager = new ResourceManager("line-orientation", new Source(), [new OrientationStage()], memory, new Runtime());
                await using var map = new MapSession(manager, new CameraOverlapTiles(), new("cartographic-gpu", "v1", new(0, 0, 0, 1), imported.Layers), new(), [new(0, 0, 0)]);
                map.SetViewport(new(512, 128));
                map.SetCamera(new(0, 0, zoom));
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                while (map.PublishedTiles != 1)
                {
                    map.Advance();
                    await Task.Delay(1, deadline.Token);
                }

                var canvas = new Fake2D();
                canvas.Begin();
                map.Record(canvas);
                DrawList2D recording = canvas.End();
                foreach (float dpi in new[] { 1f, 1.5f, 2f })
                {
                    var replay = new Fake2D();
                    replay.Begin();
                    replay.ConcatTransform(Matrix3x2.CreateTranslation(0.25f, 0));
                    replay.Replay(recording);
                    byte[] contract = await RecordCommandsAsync(device, replay.End(), null, dpi);
                    using var retained = new DrawingScene2D();
                    DrawingNodeId2D node = retained.Insert(retained.Root, 0, recording);
                    retained.SetTransform(node, Matrix3x2.CreateTranslation(0.25f, 0));
                    using DrawingSceneReadLease2D borrow = retained.Borrow();
                    Assert.Equal(contract, await RecordCommandsAsync(device, null, borrow, dpi));
                }
            }
        }
    }
}
