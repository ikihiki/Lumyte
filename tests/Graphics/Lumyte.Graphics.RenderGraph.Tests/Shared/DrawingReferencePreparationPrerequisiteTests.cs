using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Checks the fixed-reference-before-upload ordering required by typed Drawing2D preparation.</summary>
public sealed partial class DrawingReferencePreparationPrerequisiteTests
{
    private sealed record Storage(GraphicsResourceValue<IGraphicsBuffer<uint>> Buffer);
}
