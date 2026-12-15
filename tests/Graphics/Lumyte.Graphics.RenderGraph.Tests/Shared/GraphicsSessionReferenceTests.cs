using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Checks cached native references never extend invocation lifetimes.</summary>
public sealed partial class GraphicsSessionReferenceTests
{
    private static void AssertExpiredMetadata(IShaderReference reference)
    {
        Assert.Throws<InvalidOperationException>(() => reference.Table);
        Assert.Throws<InvalidOperationException>(() => reference.Resource);
        Assert.Throws<InvalidOperationException>(() => reference.BufferAccess);
        Assert.Throws<InvalidOperationException>(() => reference.Slot);
        Assert.Throws<InvalidOperationException>(() => reference.OffsetInBytes);
        Assert.Throws<InvalidOperationException>(() => reference.SizeInBytes);
        Assert.Throws<InvalidOperationException>(() => reference.RegistrationOffsetInBytes);
        Assert.Throws<InvalidOperationException>(() => reference.RegistrationSizeInBytes);
        Assert.Throws<InvalidOperationException>(() => reference.Count);
    }

    private sealed record Sample(GraphicsResourceValue<IGraphicsTexture> Image);
}
