using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;

namespace Lumyte.Maps.Sample;

internal static class MapTextRendering
{
    internal static DrawingPipelineBuilder2D Builder(bool scanline = true)
        => new DrawingPipelineBuilder2D()
            .Use(scanline ? DrawingPipelineComponents2D.GpuScanline : DrawingPipelineComponents2D.Standard)
            .Select(commands => commands.Any(command => command.State.PreparationGroup is DrawingPacketId2D || command is FillRectCommand2D { Paint.Root: DistanceFieldPaintNode2D }), DrawingPipelineComponents2D.PreparedContent);
}
