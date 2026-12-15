using Lumyte.Graphics.Abstractions;

namespace Lumyte.UI.Application.Tests;

/// <summary>Checks the actual presenter frame owner retains GPU resources when explicit waits fail.</summary>
public sealed partial class FrameTests
{
    private sealed class Surface(IReadOnlyList<TextureFormat> formats, bool copy) : IGraphicsSurface
    {
        public void Dispose()
        {
        }

        public SurfaceCapabilities GetCapabilities() => new()
        {
            Formats = formats,
            AlphaModes = [SurfaceAlphaMode.Opaque],
            PresentModes = [PresentMode.Fifo, PresentMode.Immediate],
            SupportedUsage = TextureUsage.RenderAttachment | (copy ? TextureUsage.CopySource : 0),
            MaxWidth = 4096,
            MaxHeight = 4096,
        };

        public IGraphicsSwapchain CreateSwapchain(SwapchainDesc desc) => throw new NotSupportedException();
    }

    private sealed class Resource : IDisposable
    {
        internal int Disposals { get; private set; }

        public void Dispose() => Disposals++;
    }

    private sealed class PendingSubmission : IGraphicsSubmission
    {
        private readonly TaskCompletionSource _pending = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public SubmissionStatus Status => SubmissionStatus.Pending;

        public void Dispose()
        {
        }

        public ValueTask WaitAsync(CancellationToken cancellationToken = default) => new(_pending.Task.WaitAsync(cancellationToken));
    }

    private sealed class Submission : IGraphicsSubmission
    {
        public SubmissionStatus Status { get; private set; } = SubmissionStatus.Pending;

        internal int Failures { get; set; }

        internal int Waits { get; private set; }

        internal int Disposals { get; private set; }

        public void Dispose() => Disposals++;

        public ValueTask WaitAsync(CancellationToken cancellationToken = default)
        {
            Waits++;
            if (Failures-- > 0)
            {
                throw new ArithmeticException("submission");
            }

            Status = SubmissionStatus.Completed;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class Image : IGraphicsSurfaceFrame
    {
        public SurfaceFrameStatus Status => SurfaceFrameStatus.Presented;

        public IGraphicsTexture Texture => throw new NotSupportedException();

        internal int Failures { get; set; }

        internal int Waits { get; private set; }

        internal int Disposals { get; private set; }

        public void Dispose() => Disposals++;

        public SurfaceStatus Present(IReadOnlyList<IGraphicsSemaphore>? waitSemaphores = null) => throw new NotSupportedException();

        public ValueTask WaitForReleaseAsync(CancellationToken cancellationToken = default)
        {
            Waits++;
            if (Failures-- > 0)
            {
                throw new ArithmeticException("presentation");
            }

            return ValueTask.CompletedTask;
        }
    }
}
