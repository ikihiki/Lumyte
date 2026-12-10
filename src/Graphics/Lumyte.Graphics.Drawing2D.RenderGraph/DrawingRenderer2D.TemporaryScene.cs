using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Scopes immediate commands to one execution while sharing raster component selection.</summary>
public sealed partial class DrawingRenderer2D
{
    private sealed class TemporaryScene : IGraphicsPipelineLifetime
    {
        private readonly DrawingScene2D _scene = new();

        internal TemporaryScene(DrawList2D commands)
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
}
