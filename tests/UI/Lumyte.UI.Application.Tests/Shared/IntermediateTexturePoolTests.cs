using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.UI.Application.Tests;

/// <summary>Checks actual presenter frames return intermediate resources only after their complete lifetime.</summary>
public sealed partial class IntermediateTexturePoolTests
{
    private sealed class Factory
    {
        internal TextureFormat Format { get; set; } = TextureFormat.Rgba8Srgb;

        internal List<Texture> Created { get; } = [];

        internal IGraphicsTexture Create(uint width, uint height)
        {
            var texture = new Texture(width, height, Format);
            Created.Add(texture);
            return texture;
        }
    }

    private sealed class Texture(uint width, uint height, TextureFormat format) : IGraphicsTexture
    {
        public uint Width => width;

        public uint Height => height;

        public uint MipLevels => 1;

        public uint ArrayLayers => 1;

        public TextureFormat Format => format;

        public TextureUsage Usage => TextureUsage.RenderAttachment | TextureUsage.Sampled | TextureUsage.CopySource;

        internal int Disposals { get; private set; }

        internal int Views { get; private set; }

        internal View? View { get; private set; }

        internal bool FailViewCreation { get; init; }

        public void Dispose() => Disposals++;

        public (uint Width, uint Height) GetMipSize(uint mipLevel) => (width, height);

        public IGraphicsTextureView CreateView(TextureViewDesc? desc = null)
        {
            if (FailViewCreation)
            {
                throw new ArithmeticException("view creation");
            }

            Views++;
            return View = new(this);
        }
    }

    private sealed class View(IGraphicsTexture texture) : IGraphicsTextureView
    {
        public IGraphicsTexture Texture => texture;

        public TextureViewInfo Info => new() { Format = texture.Format, Dimension = TextureViewDimension.D2, BaseMipLevel = 0, MipLevelCount = 1, BaseArrayLayer = 0, ArrayLayerCount = 1 };

        internal int Disposals { get; private set; }

        internal int Failures { get; set; }

        public void Dispose()
        {
            if (Failures-- > 0)
            {
                throw new ArithmeticException("view cleanup");
            }

            Disposals++;
        }
    }

    private sealed class Cleanup(Action cleanup) : IDisposable
    {
        internal int Failures { get; set; }

        public void Dispose()
        {
            if (Failures-- > 0)
            {
                throw new ArithmeticException("cleanup");
            }

            cleanup();
        }
    }

    private sealed class PreviewDefinition(bool insideQueue) : IGraphicsPipelineDefinition<int>
    {
        public void AppendTo(GraphicsPipelineBuilder builder, int input, CancellationToken cancellationToken = default)
        {
            if (!insideQueue)
            {
                throw new ArithmeticException("declare");
            }
        }
    }

    private sealed class Submission : IGraphicsSubmission
    {
        public SubmissionStatus Status => SubmissionStatus.Pending;

        internal TaskCompletionSource? Gate { get; init; }

        internal int Failures { get; set; }

        public void Dispose()
        {
        }

        public ValueTask WaitAsync(CancellationToken cancellationToken = default)
        {
            if (Failures-- > 0)
            {
                throw new ArithmeticException("submission");
            }

            return Gate is { } gate ? new(gate.Task.WaitAsync(cancellationToken)) : ValueTask.CompletedTask;
        }
    }

    private sealed class Image : IGraphicsSurfaceFrame
    {
        public SurfaceFrameStatus Status => SurfaceFrameStatus.Presented;

        public IGraphicsTexture Texture => throw new NotSupportedException();

        internal TaskCompletionSource? Gate { get; init; }

        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal int Failures { get; set; }

        public void Dispose()
        {
        }

        public SurfaceStatus Present(IReadOnlyList<IGraphicsSemaphore>? waitSemaphores = null) => SurfaceStatus.Success;

        public ValueTask WaitForReleaseAsync(CancellationToken cancellationToken = default)
        {
            Started.TrySetResult();
            if (Failures-- > 0)
            {
                throw new ArithmeticException("presentation");
            }

            return Gate is { } gate ? new(gate.Task.WaitAsync(cancellationToken)) : ValueTask.CompletedTask;
        }
    }
}
