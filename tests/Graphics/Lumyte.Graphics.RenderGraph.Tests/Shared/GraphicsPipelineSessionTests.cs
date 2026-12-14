using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Exercises session ownership through ordinary public template recording.</summary>
public sealed partial class GraphicsPipelineSessionTests
{
    private sealed record Sample(GraphicsResourceValue<IGraphicsTexture> Image);
}
