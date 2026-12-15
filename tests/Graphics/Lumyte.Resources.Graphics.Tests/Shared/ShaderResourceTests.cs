using System.Text;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Resources.Graphics.Tests;

/// <summary>Verifies shader loading, device recovery and graph-owned resource generations.</summary>
public sealed partial class ShaderResourceTests
{
    private static ShaderArtifact Artifact() => ShaderArtifact.PackTarget(
        ShaderTarget.Wgsl, ShaderStage.Compute, "main", "test", Encoding.UTF8.GetBytes("@compute @workgroup_size(1) fn main() {}"), "{}");

    private sealed class TextureStage : IResourceSourceStage<IGraphicsTexture>
    {
        public ValueTask<IGraphicsTexture> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken) => new(new Texture());

        public ValueTask ReleaseAsync(IGraphicsTexture resource)
        {
            resource.Dispose();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class Texture : IGraphicsTexture
    {
        public uint Width => 4;

        public uint Height => 4;

        public uint MipLevels => 1;

        public uint ArrayLayers => 1;

        public TextureFormat Format => TextureFormat.Rgba8Unorm;

        public TextureUsage Usage => TextureUsage.Sampled;

        internal bool Disposed { get; private set; }

        public (uint Width, uint Height) GetMipSize(uint mipLevel) => (4, 4);

        public IGraphicsTextureView CreateView(TextureViewDesc? desc = null) => throw new NotSupportedException();

        public void Dispose() => Disposed = true;
    }

    private sealed class MemorySource(byte[] binary, bool lengthKnown) : IResourceSource
    {
        public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default) => new(new Snapshot(id, binary, lengthKnown));

        public ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default) => new("1");
    }

    private sealed class ShaderSource : IResourceSource
    {
        public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default) => new(new Snapshot(id, Artifact().GetBinary()));

        public ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default) => new("1");
    }

    private sealed class Snapshot(ResourceId id, byte[] binary, bool lengthKnown = true) : ResourceSourceSnapshot
    {
        public override ResourceId Id => id;

        public override string Revision => "1";

        public override long? Length => lengthKnown ? binary.Length : null;

        public override bool CanReadRange => false;

        public override ValueTask<Stream> OpenReadAsync(long offset = 0, long? length = null, CancellationToken cancellationToken = default) => new(new MemoryStream(binary, writable: false));

        public override ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
