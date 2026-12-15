using System.Diagnostics.CodeAnalysis;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Validation;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Tests transactional queue diagnostics against managed command and resource identities.</summary>
public sealed partial class ValidationSubmissionTests
{
    private static readonly BarrierScope _write = new(PipelineStage.Copy, ResourceAccess.CopyWrite);
    private static readonly BarrierScope _read = new(PipelineStage.Copy, ResourceAccess.CopyRead);

    private static void CheckInvalid(bool enabled, Action action)
    {
        if (enabled)
        {
            Assert.Throws<InvalidOperationException>(action);
        }
        else
        {
            action();
        }
    }

    private static void Commit(GraphicsValidation? validation, IReadOnlyList<IGraphicsCommandBuffer> commands)
    {
        if (validation != null)
        {
            GraphicsValidation.SubmissionState prepared = validation.PrepareSubmission(commands);
            validation.CommitSubmission(prepared);
        }
    }

    private static TextureBarrierDesc Transition(IGraphicsTexture texture, TextureState beforeState, TextureState afterState, BarrierScope before, BarrierScope after)
        => new() { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = beforeState, AfterState = afterState, Before = before, After = after };

    private sealed class FakeMetadataSource(IShaderReferenceMetadata value) : IShaderDataSource
    {
        /// <summary>Gets the unused layout for this sequencing-only source.</summary>
        public IShaderDataLayout Layout => throw new NotSupportedException();

        /// <summary>Gets the logical backing size.</summary>
        public ulong SizeInBytes => 1;

        /// <summary>Gets the unused memory preference.</summary>
        public MemoryPreference Memory => default;

        /// <summary>Gets the source identity.</summary>
        public object ShaderHandle => this;

        internal IShaderReferenceMetadata Value { get; set; } = value;

        public bool TryGetDependencies([NotNullWhen(true)] out IShaderReferenceMetadata? dependencies)
        {
            dependencies = Value;
            return true;
        }

        /// <summary>Validates this always-live managed source.</summary>
        public void ValidateAlive()
        {
        }
    }

    private sealed class FakeReference : IValidatedShaderReference
    {
        public bool Alive { get; set; } = true;

        public int ValidationCount { get; private set; }

        /// <summary>Revalidates the captured registration identity.</summary>
        public void ValidateRegistration()
        {
            ValidationCount++;
            if (!Alive)
            {
                throw new InvalidOperationException("Registration was released after capture.");
            }
        }
    }

    private sealed class FakeSemaphore : IGraphicsSemaphore
    {
        /// <summary>Disposes the managed fake.</summary>
        public void Dispose()
        {
        }
    }

    private sealed class FakeTexture : IGraphicsTexture
    {
        public uint Width => 1;

        public uint Height => 1;

        public uint MipLevels => 1;

        public uint ArrayLayers => 1;

        public TextureFormat Format => TextureFormat.Rgba8Unorm;

        public TextureUsage Usage => TextureUsage.CopySource | TextureUsage.CopyDestination;

        /// <summary>Gets the single mip size.</summary>
        /// <param name="mipLevel">The mip index.</param>
        /// <returns>The one-pixel dimensions.</returns>
        public (uint Width, uint Height) GetMipSize(uint mipLevel) => mipLevel == 0 ? (1u, 1u) : throw new ArgumentOutOfRangeException(nameof(mipLevel));

        /// <summary>Rejects unsupported view creation.</summary>
        /// <param name="desc">The view description.</param>
        /// <returns>No view is created.</returns>
        public IGraphicsTextureView CreateView(TextureViewDesc? desc = null) => throw new NotSupportedException();

        /// <summary>Disposes the managed fake.</summary>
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
