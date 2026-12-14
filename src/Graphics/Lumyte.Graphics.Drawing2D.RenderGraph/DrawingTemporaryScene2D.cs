using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

internal sealed class DrawingTemporaryScene2D : IGraphicsPipelineLifetime
{
    private readonly DrawingScene2D _scene = new();

    internal DrawingTemporaryScene2D(DrawList2D commands)
    {
        _scene.Insert(_scene.Root, 0, commands);
        Read = _scene.Borrow();
    }

    internal DrawingSceneReadLease2D Read { get; }

    public void Validate() => _ = Read.Revision;

    public void Dispose()
    {
        Read.Dispose();
        _scene.Dispose();
    }
}
