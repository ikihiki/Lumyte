using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Lumyte.Virtualization;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks whole-item rasterization and reuse by virtual lists.</summary>
public sealed partial class SceneRasterizationGpuTests
{
    private sealed class RowCommands : IVirtualContentSource<int, DrawingScene2D>
    {
        public long EstimateCpuBytes(VirtualItem<int> item) => 4096;

        public ValueTask<VirtualContent<DrawingScene2D>> PrepareAsync(VirtualItem<int> item, VirtualBuildContext context, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var canvas = new Canvas2D();
            canvas.Begin();
            var color = new SRgba<float>(item.Key == 0 ? 1 : 0, item.Key == 1 ? 1 : 0, item.Key == 2 ? 1 : 0, 1);
            canvas.FillRect(new(0, 0, (float)item.Bounds.Width, (float)item.Bounds.Height), color);
            DrawList2D commands = canvas.End();
            var scene = new DrawingScene2D();
            scene.Insert(scene.Root, 0, commands);
            return ValueTask.FromResult(new VirtualContent<DrawingScene2D>(scene, EstimateCpuBytes(item), scene));
        }
    }
}
