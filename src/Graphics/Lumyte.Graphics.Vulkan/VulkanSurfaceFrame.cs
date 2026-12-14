using Lumyte.Graphics.Abstractions;
using Silk.NET.Vulkan;

namespace Lumyte.Graphics.Vulkan;

internal sealed class VulkanSurfaceFrame : IGraphicsSurfaceFrame
{
    private readonly VulkanSwapchain _swapchain;
    private VulkanTexture? _texture;
    private uint _index;
    private bool _presented;
    private bool _deviceLost;
    private VulkanSubmission? _acquisition;
    private VulkanSubmission? _presentation;

    internal unsafe VulkanSurfaceFrame(VulkanSwapchain swapchain)
    {
        _swapchain = swapchain;
        Lifetime = new(IsNativeReleased);
        var fenceInfo = new FenceCreateInfo { SType = StructureType.FenceCreateInfo };
        try
        {
            Owner.CheckResult(Owner.Api.CreateFence(Owner.NativeDevice, &fenceInfo, null, out Fence acquireFence), "CreateFence");
            AcquireFence = acquireFence;
            Owner.CheckResult(Owner.Api.CreateFence(Owner.NativeDevice, &fenceInfo, null, out Fence presentFence), "CreateFence");
            PresentFence = presentFence;
        }
        catch
        {
            ReleaseUnacquired();
            throw;
        }
    }

    public SurfaceFrameStatus Status => Lifetime.Status;

    public IGraphicsTexture Texture => _texture ?? throw new InvalidOperationException("This frame has no acquired image.");

    internal VulkanDevice Owner => _swapchain.Owner;

    internal SurfaceFrameLifetime Lifetime { get; }

    internal Fence AcquireFence { get; }

    internal Fence PresentFence { get; }

    public SurfaceStatus Present(IReadOnlyList<IGraphicsSemaphore>? waitSemaphores = null)
    {
        Lifetime.ValidatePresent();

        var waits = new Silk.NET.Vulkan.Semaphore[waitSemaphores?.Count ?? 0];
        for (int i = 0; i < waits.Length; i++)
        {
            if (waitSemaphores![i] is not VulkanSemaphore semaphore || !ReferenceEquals(semaphore.Owner, Owner))
            {
                throw new ArgumentException("Presentation semaphore belongs to another device.", nameof(waitSemaphores));
            }

            waits[i] = semaphore.Native;
        }

        SurfaceStatus status = _swapchain.Present(_index, waits, PresentFence);

        _presented = true;
        _deviceLost = status == SurfaceStatus.DeviceLost;
        Lifetime.MarkPresented();
        return status;
    }

    public async ValueTask WaitForReleaseAsync(CancellationToken cancellationToken = default)
    {
        VulkanSubmission? acquisition = null;
        VulkanSubmission? presentation = null;
        lock (Lifetime)
        {
            ObjectDisposedException.ThrowIf(Status == SurfaceFrameStatus.Disposed, this);
            cancellationToken.ThrowIfCancellationRequested();

            // Native fence ownership moves to the shared wait only on the slow
            // path. A canceled client may retry without registering a second wait.
            if (!Released(AcquireFence))
            {
                acquisition = _acquisition ??= new(Owner, [], AcquireFence, Owner.Presentation.Releases);
            }

            if (_presented && !Released(PresentFence))
            {
                presentation = _presentation ??= new(Owner, [], PresentFence, Owner.Presentation.Releases);
            }
        }

        try
        {
            if (acquisition is not null)
            {
                await acquisition.WaitAsync(cancellationToken).ConfigureAwait(false);
            }

            if (presentation is not null)
            {
                await presentation.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        catch (GraphicsDeviceLostException) when (Owner.Status == GraphicsDeviceStatus.Lost)
        {
            // As in the status-only path, device loss ends native image use.
        }
    }

    public void Dispose()
    {
        lock (Lifetime)
        {
            if (Status == SurfaceFrameStatus.Disposed)
            {
                return;
            }

            if (!IsNativeReleased())
            {
                throw new InvalidOperationException("Native presentation synchronization is still in flight.");
            }

            if (!_presented && !_deviceLost && Owner.Status == GraphicsDeviceStatus.Ready)
            {
                _swapchain.ReleaseImage(_index);
            }

            _texture!.DisposeLease();
            ReleaseUnacquired();
            Lifetime.MarkDisposed();
        }
    }

    internal void SetImage(uint index, Image image)
    {
        _index = index;
        SwapchainDesc desc = _swapchain.Configuration;
        _texture = new(Owner, new() { Width = desc.Width, Height = desc.Height, Format = desc.Format, Usage = desc.Usage }, image, Lifetime);
    }

    internal void ReleaseUnacquired()
    {
        ReleaseFence(PresentFence, _presentation);
        ReleaseFence(AcquireFence, _acquisition);
    }

    private unsafe void ReleaseFence(Fence fence, VulkanSubmission? wait)
    {
        if (wait is not null)
        {
            // A status query can observe a signaled fence while the native
            // waiter is still returning. Its owner defers destruction until then.
            wait.Dispose();
        }
        else if (fence.Handle != 0)
        {
            Owner.Api.DestroyFence(Owner.NativeDevice, fence, null);
        }
    }

    private bool IsNativeReleased() => Released(AcquireFence) && (!_presented || Released(PresentFence));

    private bool Released(Fence fence)
    {
        if (_deviceLost || Owner.Status == GraphicsDeviceStatus.Lost)
        {
            return true;
        }

        Result result = Owner.Api.GetFenceStatus(Owner.NativeDevice, fence);
        if (result == Result.NotReady)
        {
            return false;
        }

        if (result == Result.ErrorDeviceLost)
        {
            Owner.ReportLoss("Vulkan surface fence failed: device lost.");
            _deviceLost = true;
            return true;
        }

        Owner.CheckResult(result, "GetFenceStatus");
        return true;
    }
}
