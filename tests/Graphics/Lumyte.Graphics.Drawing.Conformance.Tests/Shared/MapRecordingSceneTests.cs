using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks the real map adapter through the shared retained graphics session.</summary>
public sealed partial class MapRecordingTests
{
    private sealed class SceneTestPipeline(DrawingRenderer2D renderer, DrawingPipelineResources2D resources) : IGraphicsPipelineDefinition<(DrawingSceneReadLease2D Scene, DrawingTarget2D Target)>
    {
        public void AppendTo(GraphicsPipelineBuilder builder, (DrawingSceneReadLease2D Scene, DrawingTarget2D Target) input, CancellationToken cancellationToken = default)
            => renderer.AppendTo(builder, input.Scene, input.Target, resources, cancellationToken);
    }
}
