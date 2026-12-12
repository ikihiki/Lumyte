using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

// Raster caching changes the frame's presentation, never the ownership of packet data.
internal sealed class DrawingPacketSceneState2D : IDrawingSceneComponentState2D
{
    private readonly DrawingRasterCacheSceneState2D _presentation;

    internal DrawingPacketSceneState2D(GraphicsRendererStorage owner, DrawingComponentPolicy2D policy)
    {
        DrawingComponentPolicy2D fallback = policy.Excluding(DrawingPipelineComponents2D.PreparedContent);
        var commands = new DrawingPacketCommandBuffer2D(owner, fallback);
        _presentation = new(owner, commands, command => DrawingRasterCacheSceneState2D.SolidGeometry(command) || command is FillRectCommand2D { Paint.Root: DistanceFieldPaintNode2D { ImmutableSource: true } });
    }

    public void Dispose() => _presentation.Dispose();

    public void Recorded(IGraphicsCommandBuffer commands) => _presentation.Recorded(commands);

    public bool Complete(IGraphicsCommandBuffer commands) => _presentation.Complete(commands);

    public void Append(GraphicsPipelineBuilder builder, DrawingComponentScene2D source, DrawingTarget2D target, DrawingPipelineResources2D resources, DeviceCaps caps, CancellationToken token, Predicate<DrawingSceneEntry2D>? select = null)
        => _presentation.Append(builder, source, target, resources, caps, token, select);
}
