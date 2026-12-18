using System.Numerics;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Tests;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Painter sorting is independent from collision placement and uses original symbol anchors.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Viewport-y and source order diverge in actual overlapping contract and survive retained replay.</summary>
    /// <returns>CPU command contracts and deterministic managed ownership checks.</returns>
    [Fact]
    public async Task SymbolZOrderCommandsAsync()
    {
        using var device = new CpuGraphicsDevice();
        foreach (string mode in new[] { "source", "viewport-y", "auto" })
        {
            foreach (bool keyed in new[] { false, true })
            {
                await using SymbolOrderScene scene = await SymbolOrderScene.CreateAsync(true, false, false, ordering: "\"" + mode + "\"", viewportCase: true, keyed: keyed);
                var canvas = new Fake2D();
                canvas.Begin();
                scene.Map.Record(canvas);
                DrawList2D recording = canvas.End();
                bool red = mode == "viewport-y" || (mode == "auto" && !keyed);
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
