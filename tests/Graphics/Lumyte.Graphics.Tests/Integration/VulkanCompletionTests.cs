using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Shared;
using Lumyte.Graphics.Vulkan;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks native completion dispatch without timing-dependent assertions.</summary>
public sealed partial class VulkanCompletionTests
{
    /// <summary>Checks that queued waits share one non-pool worker and idle disposal drains publication.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task DispatcherSharesOneSleepingWorkerAsync()
    {
        using var dispatcher = new VulkanCompletionDispatcher();
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var first = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var second = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        bool poolThread = true;
        dispatcher.Enqueue(() =>
        {
            poolThread = Thread.CurrentThread.IsThreadPoolThread;
            int thread = Environment.CurrentManagedThreadId;
            entered.Set();
            release.Wait();
            return () => first.SetResult(thread);
        });
        try
        {
            Assert.True(entered.Wait(TimeSpan.FromSeconds(10)));
            dispatcher.Enqueue(() =>
            {
                int thread = Environment.CurrentManagedThreadId;
                return () => second.SetResult(thread);
            });
            Assert.False(first.Task.IsCompleted);
            Assert.False(second.Task.IsCompleted);
            Assert.Throws<InvalidOperationException>(dispatcher.Dispose);
        }
        finally
        {
            release.Set();
        }

        Assert.Equal(await first.Task.WaitAsync(TimeSpan.FromSeconds(10)), await second.Task.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.False(poolThread);
    }

    /// <summary>Checks caller cancellation cannot consume or cancel shared native completion.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task CancellationLeavesNativeWaitRunningAsync()
    {
        using var dispatcher = new VulkanCompletionDispatcher();
        using var release = new ManualResetEventSlim();
        using var cancel = new CancellationTokenSource();
        var complete = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        dispatcher.Enqueue(() =>
        {
            release.Wait();
            return () => complete.SetResult();
        });
        try
        {
            Task canceled = complete.Task.WaitAsync(cancel.Token);
            Task survivor = complete.Task.WaitAsync(CancellationToken.None);
            cancel.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => canceled);
            Assert.False(survivor.IsCompleted);
        }
        finally
        {
            release.Set();
        }

        await complete.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    /// <summary>Checks that loss subscribers can stop and join the native worker without self-joining.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task LossSubscriberCanDisposeDispatcherAsync()
    {
        using var dispatcher = new VulkanCompletionDispatcher();
        var lifetime = new GraphicsDeviceLifetime(new object());
        var notified = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int worker = 0;
        lifetime.DeviceLost += (_, _) =>
        {
            try
            {
                Assert.NotEqual(worker, Environment.CurrentManagedThreadId);
                dispatcher.Dispose();
                notified.SetResult();
            }
            catch (Exception error)
            {
                notified.SetException(error);
            }
        };
        dispatcher.Enqueue(() =>
        {
            worker = Environment.CurrentManagedThreadId;
            return () => lifetime.ReportLossDeferred("test", "native loss");
        });
        await notified.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(GraphicsDeviceStatus.Lost, lifetime.Status);
    }

    /// <summary>Checks a native wait error does not authorize destroying still-pending GPU work.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task FailedNativeWaitKeepsRetirementGuardAsync()
    {
        using var dispatcher = new VulkanCompletionDispatcher();
        var published = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool retired = false;
        dispatcher.Enqueue(() => () => published.SetResult(), () => Volatile.Read(ref retired));
        await published.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Throws<InvalidOperationException>(dispatcher.Dispose);
        Volatile.Write(ref retired, true);
        dispatcher.Dispose();
    }
}
