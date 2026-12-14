using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Checks precompile dependency identity, stable ordering and validation failure ordering.</summary>
public sealed partial class GraphicsPrecompileStorageTests
{
    private sealed record BufferValue(GraphicsResourceValue<IGraphicsBuffer<uint>> Buffer);
}
