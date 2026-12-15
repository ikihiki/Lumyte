using System.Numerics;
using System.Runtime.InteropServices;
using Lumyte.Graphics.Hosting;
using Lumyte.Resources;

namespace Lumyte.Graphics.Drawing.Tests;

/// <summary>Checks generic GPU resource definitions publish uploaded meshes and pin graph generations.</summary>
public sealed partial class ModelResourceTests
{
    private sealed class CpuStage : IResourceSourceStage<ModelMeshData>
    {
        public ValueTask<ModelMeshData> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            ModelVertex[] vertices =
            [
                new(Vector3.Zero, Vector3.UnitZ, new(1, 0, 0, 1), Vector2.Zero, Vector4.One),
                new(Vector3.UnitX, Vector3.UnitZ, new(1, 0, 0, 1), Vector2.UnitX, Vector4.One),
                new(Vector3.UnitY, Vector3.UnitZ, new(1, 0, 0, 1), Vector2.UnitY, Vector4.One),
            ];
            return new(new ModelMeshData(MemoryMarshal.AsBytes(vertices.AsSpan()).ToArray(), new ushort[] { 0, 1, 2 }));
        }

        public ValueTask ReleaseAsync(ModelMeshData resource) => ValueTask.CompletedTask;
    }

    private sealed class Factory : IGraphicsDeviceFactory
    {
        public ValueTask<IGraphicsDeviceOwner> CreateAsync(CancellationToken cancellationToken = default)
            => ValueTask.FromResult<IGraphicsDeviceOwner>(new ModelTestDevice());
    }

    private sealed class UnusedSource : IResourceSource
    {
        public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default) => ValueTask.FromResult<string?>(null);
    }
}
