using System.Numerics;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Memory;
using Lumyte.Resources;
using Lumyte.Tests;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Actual decoded wire numeric types and literal styles must produce identical 2D commands.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>MVT source floats and integer variants drive dynamic radius, symbol size/rotation/opacity without coercion.</summary>
    /// <returns>Fixed 2D command snapshots and ordinary Session ownership checks without a GPU.</returns>
    [Fact]
    public async Task TypedMvtNumericCommandsAsync()
    {
        using var device = new CpuGraphicsDevice();
        foreach (int kind in new[] { 0, 1, 2, 3, 4 })
        {
            await using var memory = new MemoryManager();
            await using var manager = new ResourceManager("numeric-mvt-gpu", new Source(), [new NumericWireStage(kind)], memory, new Runtime());
            foreach (float dpi in new[] { 1f, 1.5f, 2f })
            {
                byte[]? reference = null;
                foreach (bool literal in new[] { true, false })
                {
                    MapStyle imported = MapLibreStyle.Parse(MapNumericWireFixture.Style(kind, literal), "cartographic-gpu", "v1", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = RectangleLayout("marker", 1) });
                    await using var map = new MapSession(manager, new CartographicTiles(), new("cartographic-gpu", "v1", new(0, 0, 0, 1), imported.Layers), new(), [new(0, 0, 0)]);
                    map.SetViewport(new(512, 128));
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
                    var replay = new Fake2D();
                    replay.Begin();
                    replay.ConcatTransform(Matrix3x2.CreateTranslation(0.25f, 0));
                    replay.Replay(recording);
                    byte[] contract = await RecordCommandsAsync(device, replay.End(), null, dpi);
                    byte intensity = kind < 2 ? (byte)188 : (byte)255;

                    if (reference is null)
                    {
                        reference = contract;
                    }
                    else
                    {
                        Assert.Equal(reference, contract);
                        using var retained = new DrawingScene2D();
                        DrawingNodeId2D node = retained.Insert(retained.Root, 0, recording);
                        retained.SetTransform(node, Matrix3x2.CreateTranslation(0.25f, 0));
                        using DrawingSceneReadLease2D borrow = retained.Borrow();
                        Assert.Equal(reference, await RecordCommandsAsync(device, null, borrow, dpi));
                    }
                }
            }
        }
    }
}
