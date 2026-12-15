using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Validation;
using Xunit;

namespace Lumyte.Graphics.Direct3D12.Tests;

/// <summary>Category-specific test cases.</summary>
public sealed partial class PartialSubmissionTests
{
    /// <summary>Checks desktop presentation capabilities are opt-in and survive validation decoration.</summary>
    [Fact]
    public void PresentationCapabilitiesAreIndependent()
    {
        var defaults = new DeviceCaps();
        Assert.False(defaults.SupportsFrameOverlap);
        Assert.False(defaults.SupportsOrderedPresentation);
        using var raw = new Direct3D12Device(new FakeQueueDriver());
        using var device = new ValidationDevice(raw);
        Assert.True(device.Caps.SupportsFrameOverlap);
        Assert.True(device.Caps.SupportsOrderedPresentation);
        DeviceCaps serial = device.Caps with { SupportsFrameOverlap = false };
        Assert.True(serial.SupportsOrderedPresentation);
        Assert.True(device.Caps.SupportsFrameOverlap);
    }

    /// <summary>Retains only successfully issued dependencies when a later operation and recovery marker fail.</summary>
    /// <param name="commands">Whether the submission includes a real managed command object.</param>
    /// <param name="failure">The native operation to fail.</param>
    /// <returns>The asynchronous verification.</returns>
    [Theory]
    [InlineData(true, "wait")]
    [InlineData(false, "wait")]
    [InlineData(true, "signal")]
    [InlineData(false, "signal")]
    [InlineData(true, "completion")]
    [InlineData(false, "completion")]
    public async Task PartialFailureRetainsIssuedOperationsUntilDeviceRemovalAsync(bool commands, string failure)
    {
        var driver = new FakeQueueDriver();
        using var device = new Direct3D12Device(driver);
        Direct3D12Semaphore[] waits = CreateSemaphores(device, 3);
        Direct3D12Semaphore[] signals = CreateSemaphores(device, 3);
        IGraphicsSubmission producer = device.Queue.Submit(new QueueSubmitDesc { SignalSemaphores = waits });
        nint producerFence = driver.Created[^1];
        Direct3D12CommandBuffer? command = commands ? CreateCommand(device) : null;
        nint[] expectedCommands = command == null ? [] : [command.Native];
        int producerSignals = driver.Signals.Count;
        driver.Failure = failure;
        driver.FailAt = failure == "completion" ? 1 : 2;
        driver.FailRecovery = true;
        var desc = new QueueSubmitDesc
        {
            CommandBuffers = command == null ? [] : [command],
            WaitSemaphores = waits.Select(Wait).ToArray(),
            SignalSemaphores = signals,
        };

        Assert.Same(driver.PrimaryError, Assert.Throws<InvalidOperationException>(() => device.Queue.Submit(desc)));
        Direct3D12Submission failed = Assert.IsType<Direct3D12Submission>(device.FailedSubmission);
        nint recoveryFence = driver.Created[^1];
        Assert.True(failed.HasNativeUse);
        Assert.Null(failed.NextFailed);
        Assert.Same(driver.RecoveryError, failed.RecoveryError);
        Assert.NotSame(driver.PrimaryError, failed.RecoveryError);
        Assert.Equal(failure == "wait" ? 2 : 3, driver.WaitAttempts);
        Assert.Equal(failure == "wait" ? 1 : 3, driver.Waits.Count);
        Assert.Equal(failure == "wait" ? 0 : failure == "signal" ? 2 : 3, driver.SignalAttempts);
        Assert.Equal(producerSignals + (failure == "wait" ? 0 : failure == "signal" ? 1 : 3), driver.Signals.Count);
        Assert.Equal(failure == "wait" || command == null ? 0 : 1, driver.Executions.Count);
        if (failure != "wait" && command != null)
        {
            Assert.Equal(expectedCommands, Assert.Single(driver.Executions));
            Assert.Equal(CommandBufferState.Submitted, command.State);
        }

        for (int i = 0; i < waits.Length; i++)
        {
            bool consumed = failure != "wait" || i == 0;
            Assert.Equal(consumed ? 2UL : 1UL, waits[i].WaitValue);
            Assert.Equal(2UL, waits[i].SignalValue);
            AssertSignalState(device, waits[i], !consumed);
            bool signaled = failure == "completion" || (failure == "signal" && i == 0);
            Assert.Equal(signaled ? 2UL : 1UL, signals[i].SignalValue);
            Assert.Equal(1UL, signals[i].WaitValue);
            AssertSignalState(device, signals[i], signaled);
        }

        Assert.Equal(waits.Take(failure == "wait" ? 1 : 3).Select(semaphore => (semaphore.Native, 1UL)), driver.Waits);
        Assert.Equal(signals.Take(failure == "wait" ? 0 : failure == "signal" ? 1 : 3).Select(semaphore => (semaphore.Native, 1UL)), driver.Signals.Skip(producerSignals));

        // Retire the producer first: its ownership must not conceal the partial consumer's use.
        driver.Complete(producerFence);
        await producer.WaitAsync();
        producer.Dispose();

        // Native retention is independent of the optional validation decorator.
        Assert.Same(failed, device.FailedSubmission);
        Assert.DoesNotContain(recoveryFence, driver.Released);

        Assert.Throws<InvalidOperationException>(() => device.Dispose());
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => device.WaitForRetirementAsync(canceled.Token).AsTask());
        device.RetireCompletedFailedSubmissions();
        Assert.Same(failed, device.FailedSubmission);
        Assert.DoesNotContain(recoveryFence, driver.Released);
        Assert.Equal(0UL, driver.Completed(recoveryFence));
        Assert.DoesNotContain(recoveryFence, driver.CompletionSignals);
        Assert.Empty(driver.CompletionWaits);

        // No marker was ever issued: only confirmed native removal permits retirement.
        driver.Removed = unchecked((int)0x887A0005);
        await device.WaitForRetirementAsync();
        Assert.Null(device.FailedSubmission);
        Assert.Equal(SubmissionStatus.Disposed, failed.Status);
        Assert.Equal(1, driver.Released.Count(value => value == recoveryFence));
        Assert.Equal(0UL, driver.Completed(recoveryFence));
        if (command != null)
        {
            Assert.Equal(failure == "wait" ? CommandBufferState.Executable : CommandBufferState.Faulted, command.State);
            ReleaseCommandTracker(device, command);
        }

        foreach (Direct3D12Semaphore semaphore in waits.Concat(signals))
        {
            semaphore.Dispose();
        }
    }

    /// <summary>Abandons a submission that failed before any native operation without consuming binary state.</summary>
    /// <param name="failure">The first operation to fail.</param>
    /// <returns>The asynchronous verification.</returns>
    [Theory]
    [InlineData("wait")]
    [InlineData("signal")]
    [InlineData("execute")]
    public async Task FirstOperationFailureAbandonsUnissuedSubmissionAsync(string failure)
    {
        var driver = new FakeQueueDriver();
        using var device = new Direct3D12Device(driver);
        var semaphore = (Direct3D12Semaphore)device.CreateSemaphore();
        if (failure == "wait")
        {
            IGraphicsSubmission producer = device.Queue.Submit(new QueueSubmitDesc { SignalSemaphores = [semaphore] });
            driver.Complete(driver.Created[^1]);
            await producer.WaitAsync();
            producer.Dispose();
        }

        Direct3D12CommandBuffer? command = failure == "execute" ? CreateCommand(device) : null;
        driver.Failure = failure;
        driver.FailAt = 1;
        driver.FailRecovery = true;
        var desc = new QueueSubmitDesc
        {
            CommandBuffers = command == null ? [] : [command],
            WaitSemaphores = failure == "wait" ? [Wait(semaphore)] : [],
            SignalSemaphores = failure == "signal" ? [semaphore] : [],
        };
        int completionAttempts = driver.CompletionAttempts;
        Assert.Same(driver.PrimaryError, Assert.Throws<InvalidOperationException>(() => device.Queue.Submit(desc)));
        nint unusedFence = driver.Created[^1];
        Assert.Null(device.FailedSubmission);
        Assert.Equal(1, driver.Released.Count(value => value == unusedFence));
        Assert.Equal(completionAttempts, driver.CompletionAttempts);
        Assert.Empty(driver.Waits);
        Assert.Empty(driver.Executions);
        Assert.Equal(failure == "wait" ? 1 : 0, driver.WaitAttempts);
        Assert.Equal(failure == "signal" ? 1 : 0, driver.SignalAttempts);
        Assert.Equal(failure == "execute" ? 1 : 0, driver.ExecuteAttempts);
        Assert.Equal(failure == "wait" ? 1 : 0, driver.Signals.Count);
        Assert.Equal(1UL, semaphore.WaitValue);
        Assert.Equal(failure == "wait" ? 2UL : 1UL, semaphore.SignalValue);
        AssertSignalState(device, semaphore, failure == "wait");
        if (command != null)
        {
            Assert.Equal(CommandBufferState.Executable, command.State);
            ReleaseCommandTracker(device, command);
        }

        semaphore.Dispose();
    }

    /// <summary>Retires a successful recovery marker only after actual completion, not cancellation of its waiter.</summary>
    /// <param name="commands">Whether a command accompanies the semaphore operations.</param>
    /// <returns>The asynchronous verification.</returns>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RecoveryMarkerWaitCancellationDoesNotRetireNativeUseAsync(bool commands)
    {
        var driver = new FakeQueueDriver();
        using var device = new Direct3D12Device(driver);
        Direct3D12Semaphore[] signals = CreateSemaphores(device, 2);
        Direct3D12CommandBuffer? command = commands ? CreateCommand(device) : null;
        driver.Failure = "signal";
        driver.FailAt = 2;
        Assert.Same(driver.PrimaryError, Assert.Throws<InvalidOperationException>(() => device.Queue.Submit(new QueueSubmitDesc
        {
            CommandBuffers = command == null ? [] : [command],
            SignalSemaphores = signals,
        })));
        Direct3D12Submission failed = Assert.IsType<Direct3D12Submission>(device.FailedSubmission);
        nint recoveryFence = driver.Created[^1];
        Assert.Null(failed.RecoveryError);
        Assert.Contains(recoveryFence, driver.CompletionSignals);
        using var canceled = new CancellationTokenSource();
        Task waiting = device.WaitForRetirementAsync(canceled.Token).AsTask();
        Assert.False(waiting.IsCompleted);
        Assert.Equal(recoveryFence, Assert.Single(driver.CompletionWaits));
        canceled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        device.RetireCompletedFailedSubmissions();
        Assert.Same(failed, device.FailedSubmission);
        Assert.Equal(SubmissionStatus.Pending, failed.Status);
        Assert.DoesNotContain(recoveryFence, driver.Released);
        Assert.Same(failed, device.FailedSubmission);
        Assert.DoesNotContain(signals[0].Native, driver.Released);

        Task survivor = device.WaitForRetirementAsync().AsTask();
        Assert.False(survivor.IsCompleted);
        Assert.Single(driver.CompletionWaits);
        driver.Complete(recoveryFence);
        await survivor.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Null(device.FailedSubmission);
        Assert.Equal(SubmissionStatus.Disposed, failed.Status);
        Assert.Equal(1, driver.Released.Count(value => value == recoveryFence));
        if (command != null)
        {
            Assert.Equal(CommandBufferState.Completed, command.State);
            ReleaseCommandTracker(device, command);
        }

        foreach (Direct3D12Semaphore semaphore in signals)
        {
            semaphore.Dispose();
        }
    }

    /// <summary>Native removal probes preserve original HRESULTs even after the cached device state is lost.</summary>
    [Fact]
    public void LossDoesNotReplaceNativeErrorWithReadinessRejection()
    {
        var driver = new FakeQueueDriver { Removed = unchecked((int)0x887A0005) };
        using var device = new Direct3D12Device(driver);
        const int OriginalFailure = unchecked((int)0x80004005);
        System.Runtime.InteropServices.COMException first = Assert.Throws<System.Runtime.InteropServices.COMException>(() => device.Check(OriginalFailure));
        Assert.Equal(OriginalFailure, first.HResult);
        Assert.Equal(GraphicsDeviceStatus.Lost, device.Status);
        System.Runtime.InteropServices.COMException repeated = Assert.Throws<System.Runtime.InteropServices.COMException>(() => device.Check(OriginalFailure));
        Assert.Equal(OriginalFailure, repeated.HResult);
        Assert.Equal((nint)0, device.QueueNative);
        Assert.Throws<InvalidOperationException>(() => _ = device.Native);
        device.Dispose();
        Assert.Throws<ObjectDisposedException>(() => _ = device.QueueNative);
    }

    /// <summary>The decorator borrows the driver-backed raw device and retains logical semaphore use until native completion.</summary>
    /// <returns>The completion verification.</returns>
    [Fact]
    public async Task DecoratorRetainsSemaphoreUntilNativeCompletionAsync()
    {
        var driver = new FakeQueueDriver();
        using var raw = new Direct3D12Device(driver);
        using var device = new ValidationDevice(raw);
        Assert.False(((IGraphicDevice)raw).ValidationEnabled);
        Assert.True(device.ValidationEnabled);
        using IGraphicsSemaphore semaphore = device.CreateSemaphore();
        using IGraphicsSubmission submission = device.Queue.Submit(new QueueSubmitDesc { SignalSemaphores = [semaphore] });
        Assert.Single(driver.Signals);
        Assert.Single(driver.CompletionSignals);
        Assert.Throws<InvalidOperationException>(() => semaphore.Dispose());
        nint fence = driver.Created[^1];
        driver.Complete(fence);
        await submission.WaitAsync();
        submission.Dispose();
        semaphore.Dispose();
        device.Dispose();
        Assert.Equal(GraphicsDeviceStatus.Ready, raw.Status);
        Assert.Equal(1, driver.Released.Count(value => value == fence));
    }
}
