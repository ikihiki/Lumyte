using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Checks typed resource provenance and adapter lowering through real graph compilation.</summary>
public sealed partial class GraphicsTypedResourceTests
{
    private static TextureDesc Description => new() { Width = 16, Height = 16, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.CopySource | TextureUsage.CopyDestination };

    private sealed record Image(GraphicsResourceValue<IGraphicsTexture> Texture);

    private sealed record Pair(GraphicsResourceValue<IGraphicsTexture> Source, GraphicsResourceValue<IGraphicsTexture> Destination);

    private sealed record Frame(IGraphicsTexture Source, IGraphicsTexture Destination);
}
