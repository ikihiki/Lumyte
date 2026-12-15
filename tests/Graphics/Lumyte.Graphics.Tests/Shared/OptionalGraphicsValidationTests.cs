using System.Diagnostics.CodeAnalysis;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Shared;

namespace Lumyte.Graphics.Tests;

/// <summary>Exercises paired enabled and disabled diagnostics at a fake native boundary.</summary>
public sealed partial class OptionalGraphicsValidationTests
{
    private static Lumyte.Graphics.Wgpu.WgpuDevice CreateManagedDevice()
    {
        Type type = typeof(Lumyte.Graphics.Wgpu.WgpuDevice);
        var device = (Lumyte.Graphics.Wgpu.WgpuDevice)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
        const System.Reflection.BindingFlags Fields = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        type.GetField("_lifetime", Fields)!.SetValue(device, new GraphicsDeviceLifetime(device));
        Type queueType = type.Assembly.GetType("Lumyte.Graphics.Wgpu.WgpuQueue")!;
        object queue = Activator.CreateInstance(queueType, Fields | System.Reflection.BindingFlags.Public, null, [device], null)!;
        type.GetField("<Queue>k__BackingField", Fields)!.SetValue(device, queue);
        return device;
    }

    private sealed class FakeDataSource : IShaderDataSource
    {
        public IShaderReferenceMetadata Value { get; set; } = new ShaderDependencyMetadata([]);

        public IShaderDataLayout Layout => throw new NotSupportedException();

        public ulong SizeInBytes => 4;

        public MemoryPreference Memory => MemoryPreference.Upload;

        public object ShaderHandle => this;

        public bool TryGetDependencies([NotNullWhen(true)] out IShaderReferenceMetadata? dependencies)
        {
            dependencies = Value;
            return true;
        }

        public void ValidateAlive()
        {
        }
    }

    private sealed class FakeSemaphore : IGraphicsSemaphore
    {
        public void Dispose()
        {
        }
    }

    private sealed class FakeCommand : IGraphicsCommandBuffer
    {
        public CommandBufferState State { get; private set; } = CommandBufferState.Executable;

        /// <summary>Rejects native buffer copies.</summary>
        /// <param name="source">The source slice.</param>
        /// <param name="destination">The destination slice.</param>
        public void CopyBuffer<TSource, TDestination>(BufferSlice<TSource> source, BufferSlice<TDestination> destination)
            where TSource : unmanaged
            where TDestination : unmanaged => throw new NotSupportedException();

        /// <summary>Rejects native shader-data copies.</summary>
        /// <param name="source">The source slice.</param>
        /// <param name="destination">The destination slice.</param>
        public void CopyBuffer<T>(ShaderDataSlice<T> source, ShaderDataSlice<T> destination)
            where T : struct, IShaderArguments => throw new NotSupportedException();

        /// <summary>Rejects native texture copies.</summary>
        /// <param name="source">The source region.</param>
        /// <param name="destination">The destination region.</param>
        public void CopyTexture(TextureCopyRegion source, TextureCopyRegion destination) => throw new NotSupportedException();

        /// <summary>Rejects native buffer-to-texture copies.</summary>
        /// <param name="source">The source layout.</param>
        /// <param name="destination">The destination region.</param>
        public void CopyBufferToTexture(BufferTextureCopyLayout source, TextureCopyRegion destination) => throw new NotSupportedException();

        /// <summary>Rejects native texture-to-buffer copies.</summary>
        /// <param name="source">The source region.</param>
        /// <param name="destination">The destination layout.</param>
        public void CopyTextureToBuffer(TextureCopyRegion source, BufferTextureCopyLayout destination) => throw new NotSupportedException();

        /// <summary>Rejects native barriers.</summary>
        /// <param name="barrier">The dependency description.</param>
        public void Barrier(MemoryBarrierDesc barrier) => throw new NotSupportedException();

        /// <summary>Rejects native buffer barriers.</summary>
        /// <param name="barrier">The dependency description.</param>
        public void Barrier<T>(BufferBarrierDesc<T> barrier)
            where T : unmanaged => throw new NotSupportedException();

        /// <summary>Rejects native buffer barriers.</summary>
        /// <param name="barrier">The dependency description.</param>
        public void Barrier<T>(ShaderDataBufferBarrierDesc<T> barrier)
            where T : struct, IShaderArguments => throw new NotSupportedException();

        /// <summary>Rejects native barriers.</summary>
        /// <param name="barrier">The dependency description.</param>
        public void Barrier(TextureBarrierDesc barrier) => throw new NotSupportedException();

        /// <summary>Rejects native render passes.</summary>
        /// <param name="desc">The pass description.</param>
        public IRenderEncoder BeginRenderPass(RenderPassDesc desc) => throw new NotSupportedException();

        /// <summary>Rejects native compute passes.</summary>
        /// <param name="desc">The pass description.</param>
        public IComputeEncoder BeginComputePass(ComputePassDesc desc) => throw new NotSupportedException();

        /// <summary>Marks the fake executable.</summary>
        public void Finish() => State = CommandBufferState.Executable;

        /// <summary>Disposes the managed fake.</summary>
        public void Dispose() => State = CommandBufferState.Disposed;
    }
}
