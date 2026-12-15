using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Checks retained native storage and declared capacity through public session APIs.</summary>
public sealed partial class GraphicsSessionStorageTests
{
    private sealed record BufferPayload(GraphicsResourceValue<IGraphicsBuffer<uint>> Buffer);
}
