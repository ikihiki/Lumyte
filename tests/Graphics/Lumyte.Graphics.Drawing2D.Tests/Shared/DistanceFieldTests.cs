using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks the linear-data and transform contracts for distance-field masks.</summary>
public sealed partial class DistanceFieldTests
{
    private sealed class RecordingTable : IArgumentTable
    {
        public uint TextureCapacity => 256;

        public uint SamplerCapacity => 256;

        public uint BufferCapacity => 2;

        internal List<IGraphicsTextureView> Views { get; } = [];

        public IGpuRef<IGraphicsTextureView> WriteTexture(uint slot, IGraphicsTextureView view)
        {
            Views.Add(view);
            return new ResourceReference<IGraphicsTextureView>();
        }

        public IGpuRef<IGraphicsSampler> WriteSampler(uint slot, IGraphicsSampler sampler) => new ResourceReference<IGraphicsSampler>();

        public IGpuRef<T> WriteBuffer<T>(uint slot, BufferSlice<T> range, ShaderBufferAccess access = ShaderBufferAccess.ReadOnly)
            where T : unmanaged => throw new NotSupportedException();

        public IGpuRef<T> WriteBuffer<T>(uint slot, ShaderDataSlice<T> range)
            where T : struct, IShaderArguments => throw new NotSupportedException();

        public void ReleaseTexture(uint slot)
        {
        }

        public void ReleaseSampler(uint slot)
        {
        }

        public void ReleaseBuffer(uint slot)
        {
        }

        public void Dispose()
        {
        }
    }

    private sealed class ResourceReference<T> : IGpuRef<T>
    {
        public ulong Count => 1;

        public IGpuRef<T> GetElement(ulong index) => index == 0 ? this : throw new ArgumentOutOfRangeException(nameof(index));
    }
}
