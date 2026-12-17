using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Vulkan;
using Silk.NET.Vulkan;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks native completion dispatch without timing-dependent assertions.</summary>
public sealed partial class VulkanCompletionTests
{
    /// <summary>Checks pending native waits, independent cancellation and disposal rejection before a controlled signal.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task PendingFenceWaitsUntilNativeSignalAsync()
    {
        using var device = VulkanDevice.Create();
        Fence fence = CreateFence(device);
        using var submission = new VulkanSubmission(device, [], fence);
        using var cancel = new CancellationTokenSource();
        Task canceled = submission.WaitAsync(cancel.Token).AsTask();
        Task[] survivors = Enumerable.Range(0, 8).Select(_ => submission.WaitAsync().AsTask()).ToArray();
        try
        {
            Assert.False(canceled.IsCompleted);
            Assert.All(survivors, task => Assert.False(task.IsCompleted));
            Assert.Equal(SubmissionStatus.Pending, submission.Status);
            Assert.Throws<InvalidOperationException>(submission.Dispose);
            cancel.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => canceled);
            Assert.All(survivors, task => Assert.False(task.IsCompleted));
        }
        finally
        {
            SignalFence(device, fence);
            await Task.WhenAll(survivors).WaitAsync(TimeSpan.FromSeconds(10));
        }

        Assert.Equal(SubmissionStatus.Completed, submission.Status);
    }

    /// <summary>Blocks an image-release fence while independent submissions complete on the shared queue.</summary>
    /// <returns>The pending release and concurrent queue checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task PendingImageReleaseAllowsConcurrentSubmissionsAsync()
    {
        using var device = VulkanDevice.Create();
        Assert.False(device.Caps.SupportsFrameOverlap);
        Assert.False(device.Caps.SupportsOrderedPresentation);
        using var releases = new VulkanCompletionDispatcher();
        Fence fence = CreateFence(device);
        using var release = new VulkanSubmission(device, [], fence, releases);
        using var cancel = new CancellationTokenSource();
        Task canceled = release.WaitAsync(cancel.Token).AsTask();
        Task pending = release.WaitAsync().AsTask();
        Task[] workers = Enumerable.Range(0, 4).Select(_ => Task.Run(WorkerAsync)).ToArray();
        try
        {
            cancel.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => canceled);
            await Task.WhenAll(workers).WaitAsync(TimeSpan.FromSeconds(15));
            Assert.False(pending.IsCompleted);
            Assert.Throws<InvalidOperationException>(release.Dispose);
        }
        finally
        {
            lock (device.QueueGate)
            {
                SignalFence(device, fence);
            }

            await pending.WaitAsync(TimeSpan.FromSeconds(10));
            await Task.WhenAll(workers).WaitAsync(TimeSpan.FromSeconds(10));
        }

        Assert.Equal(SubmissionStatus.Completed, release.Status);

        async Task WorkerAsync()
        {
            for (int i = 0; i < 8; i++)
            {
                using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
                commands.Finish();
                using IGraphicsSubmission submission = device.Queue.Submit([commands]);
                await submission.WaitAsync();
                Assert.Equal(CommandBufferState.Completed, commands.State);
            }
        }
    }

    /// <summary>Checks concurrent public waits and reuse after an already canceled wait on a real device.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task SubmissionSupportsConcurrentWaitersAsync()
    {
        using var device = VulkanDevice.Create();
        for (int i = 0; i < 32; i++)
        {
            using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
            commands.Finish();
            using IGraphicsSubmission submission = device.Queue.Submit([commands]);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => submission.WaitAsync(new CancellationToken(true)).AsTask());
            Task[] waits = Enumerable.Range(0, 8).Select(_ => Task.Run(async () => await submission.WaitAsync())).ToArray();
            await Task.WhenAll(waits).WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(SubmissionStatus.Completed, submission.Status);
            Assert.Equal(CommandBufferState.Completed, commands.State);
            await submission.WaitAsync();
        }
    }

    /// <summary>Checks reverse caller wait order cannot block an earlier fence behind a later pending fence.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task ReverseWaitOrderDoesNotBlockEarlierSubmissionAsync()
    {
        using var device = VulkanDevice.Create();
        Fence firstFence = CreateFence(device);
        using var first = new VulkanSubmission(device, [], firstFence);
        Fence secondFence = CreateFence(device);
        using var second = new VulkanSubmission(device, [], secondFence);
        Task later = second.WaitAsync().AsTask();
        Task earlier = first.WaitAsync().AsTask();
        SignalFence(device, firstFence);
        try
        {
            await earlier.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.False(later.IsCompleted);
        }
        finally
        {
            SignalFence(device, secondFence);
            await Task.WhenAll(earlier, later).WaitAsync(TimeSpan.FromSeconds(10));
        }
    }

    /// <summary>Checks status-only completion can dispose while a native wait is retiring.</summary>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public void StatusOnlyCompletionSupportsDeviceDisposal()
    {
        using var device = VulkanDevice.Create();
        Fence fence = CreateFence(device);
        using var submission = new VulkanSubmission(device, [], fence);
        SignalFence(device, fence);
        device.WaitForRetirementAsync().GetAwaiter().GetResult();
        Assert.Equal(SubmissionStatus.Completed, submission.Status);
        submission.Dispose();
        device.Dispose();
    }

    /// <summary>Checks a cached loss cannot turn into successful wait completion when the native fence later signals.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task ObservedLossWinsOverNativeSuccessAsync()
    {
        using var device = VulkanDevice.Create();
        Fence fence = CreateFence(device);
        using var submission = new VulkanSubmission(device, [], fence);
        Task waiting = submission.WaitAsync().AsTask();
        device.ReportCompletionLoss("controlled loss observation");
        Assert.Equal(SubmissionStatus.Failed, submission.Status);
        SignalFence(device, fence);
        await Assert.ThrowsAsync<GraphicsDeviceLostException>(() => waiting.WaitAsync(TimeSpan.FromSeconds(10)));
        await Assert.ThrowsAsync<GraphicsDeviceLostException>(() => submission.WaitAsync().AsTask());
    }
}
