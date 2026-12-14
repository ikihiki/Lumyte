using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Direct3D12.Tests;

/// <summary>Checks acquisition and post-Present fence lifetimes on a hidden WARP swapchain.</summary>
[Trait("Execution", "Integration")]
public sealed class SurfaceReleaseTests
{
    /// <summary>An earlier acquisition wait cannot retire the subsequent presentation or consume its release wait.</summary>
    /// <returns>The window owner's verification.</returns>
    [Trait("Execution", "Gpu")]
    [AgilityFact]
    public Task AcquisitionAndPresentationRetireIndependentlyAsync() => Task.Run(VerifyOnWindowThread);

    private static void VerifyOnWindowThread()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        // Keep creation, DXGI calls and destruction on the same worker. No WS_VISIBLE.
        const uint Popup = 0x80000000;
        nint window = CreateWindowExW(0, "STATIC", "Lumyte WARP", Popup, 0, 0, 64, 64, 0, 0, 0, 0);
        Assert.NotEqual(nint.Zero, window);
        try
        {
            using var device = Direct3D12Device.Create(new() { UseWarp = true, EnableDebugLayer = true });
            using IGraphicsSurface surface = device.CreateSurface(window);
            using IGraphicsSwapchain swapchain = surface.CreateSwapchain(new() { Width = 64, Height = 64 });
            using IGraphicsSemaphore acquired = device.CreateSemaphore();
            using IGraphicsSemaphore rendered = device.CreateSemaphore();
            var canceled = new CancellationToken(true);
            for (int index = 0; index < 2; index++)
            {
                SurfaceAcquireResult result = swapchain.AcquireNextFrameAsync(acquired).AsTask().GetAwaiter().GetResult();
                IGraphicsSurfaceFrame frame = result.Frame ?? throw new InvalidOperationException($"Acquire failed: {result.Status}");
                using (frame)
                {
                    try
                    {
                        Assert.ThrowsAny<OperationCanceledException>(() => Wait(frame.WaitForReleaseAsync(canceled)));
                        Wait(frame.WaitForReleaseAsync());
                        Assert.Equal(SurfaceFrameStatus.Acquired, frame.Status);

                        // A semaphore-only submission leaves the native backbuffer in PRESENT.
                        using IGraphicsSubmission submission = device.Queue.Submit(new QueueSubmitDesc
                        {
                            WaitSemaphores = [new() { Semaphore = acquired, Stages = PipelineStage.AllCommands }],
                            SignalSemaphores = [rendered],
                        });
                        try
                        {
                            SurfaceStatus status = frame.Present([rendered]);
                            Assert.True(status is SurfaceStatus.Success or SurfaceStatus.Suboptimal);
                            Assert.ThrowsAny<OperationCanceledException>(() => Wait(frame.WaitForReleaseAsync(canceled)));
                            Assert.Equal(SurfaceFrameStatus.Presented, frame.Status);
                        }
                        finally
                        {
                            Wait(submission.WaitAsync());
                        }
                    }
                    finally
                    {
                        Wait(frame.WaitForReleaseAsync());
                    }
                }

                Assert.Equal(SurfaceFrameStatus.Disposed, frame.Status);
                Assert.Throws<ObjectDisposedException>(() => Wait(frame.WaitForReleaseAsync()));
            }
        }
        finally
        {
            Assert.True(DestroyWindow(window));
        }
    }

    private static void Wait(ValueTask task) => task.AsTask().WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();

    [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern nint CreateWindowExW(uint styleEx, string className, string name, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool DestroyWindow(nint window);
}
