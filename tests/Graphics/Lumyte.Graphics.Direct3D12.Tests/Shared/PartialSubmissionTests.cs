using System.Reflection;
using System.Runtime.CompilerServices;
using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Direct3D12.Tests;

/// <summary>Exercises raw queue native-call sequencing and retention with managed driver failures and no GPU. Decorator diagnostic cases belong to Validation.Tests.</summary>
[Trait("Execution", "Integration")]
public sealed partial class PartialSubmissionTests
{
    private static Direct3D12Semaphore[] CreateSemaphores(Direct3D12Device device, int count)
        => Enumerable.Range(0, count).Select(_ => (Direct3D12Semaphore)device.CreateSemaphore()).ToArray();

    private static SemaphoreWaitDesc Wait(Direct3D12Semaphore semaphore)
        => new() { Semaphore = semaphore, Stages = PipelineStage.AllCommands };

    private static void AssertSignalState(Direct3D12Device device, Direct3D12Semaphore semaphore, bool signaled)
        => Assert.Equal(signaled, semaphore.WaitValue < semaphore.SignalValue);

    private static Direct3D12CommandBuffer CreateCommand(Direct3D12Device device)
    {
        // Deliberately bypass native allocation. Never call Dispose on this numeric-handle command.
        var command = (Direct3D12CommandBuffer)RuntimeHelpers.GetUninitializedObject(typeof(Direct3D12CommandBuffer));
        SetField(command, "_owner", device);
        SetField(command, "<Native>k__BackingField", (nint)10000);
        SetField(command, "<State>k__BackingField", CommandBufferState.Executable);
        return command;
    }

    private static void SetField(Direct3D12CommandBuffer command, string name, object value)
        => typeof(Direct3D12CommandBuffer).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(command, value);

    private static void ReleaseCommandTracker(Direct3D12Device device, Direct3D12CommandBuffer command)
    {
        Assert.NotEqual(CommandBufferState.Submitted, command.State);
        Assert.False(((IGraphicDevice)device).ValidationEnabled);
    }

    private sealed class FakeQueueDriver : IDirect3D12QueueDriver
    {
        private readonly Dictionary<nint, ulong> _completed = [];
        private readonly Dictionary<nint, TaskCompletionSource> _completion = [];
        private int _operationAttempts;
        private bool _primaryThrown;

        internal InvalidOperationException PrimaryError { get; } = new("primary native failure");

        internal InvalidOperationException RecoveryError { get; } = new("secondary recovery failure");

        internal string? Failure { get; set; }

        internal int FailAt { get; set; }

        internal bool FailRecovery { get; set; }

        internal int Removed { get; set; }

        internal int WaitAttempts { get; private set; }

        internal int SignalAttempts { get; private set; }

        internal int CompletionAttempts { get; private set; }

        internal int ExecuteAttempts { get; private set; }

        internal List<nint> Created { get; } = [];

        internal List<nint> Released { get; } = [];

        internal List<(nint Fence, ulong Value)> Waits { get; } = [];

        internal List<(nint Fence, ulong Value)> Signals { get; } = [];

        internal List<nint[]> Executions { get; } = [];

        internal List<nint> CompletionSignals { get; } = [];

        internal List<nint> CompletionWaits { get; } = [];

        public void CreateFence(Direct3D12Device owner, out nint fence)
        {
            fence = Created.Count + 1;
            Created.Add(fence);
            _completed.Add(fence, 0);
            _completion.Add(fence, new(TaskCreationOptions.RunContinuationsAsynchronously));
        }

        public void Wait(Direct3D12Device owner, nint fence, ulong value)
        {
            WaitAttempts++;
            Fail("wait");
            Waits.Add((fence, value));
        }

        public void Signal(Direct3D12Device owner, nint fence, ulong value)
        {
            // Setup producer signals precede fault arming and are excluded from attempt counts.
            if (Failure != null)
            {
                SignalAttempts++;
            }

            Fail("signal");
            Signals.Add((fence, value));
        }

        public void Execute(Direct3D12Device owner, ReadOnlySpan<nint> commands)
        {
            ExecuteAttempts++;
            Fail("execute");
            Executions.Add(commands.ToArray());
        }

        public void SignalCompletion(Direct3D12Device owner, nint fence)
        {
            CompletionAttempts++;
            if (_primaryThrown && FailRecovery)
            {
                throw RecoveryError;
            }

            Fail("completion");
            CompletionSignals.Add(fence);
        }

        public ulong Completed(nint fence) => _completed[fence];

        public int DeviceRemoved(Direct3D12Device owner) => Removed;

        public Task WaitForCompletion(Direct3D12Device owner, nint fence)
        {
            CompletionWaits.Add(fence);
            return _completion[fence].Task;
        }

        public void Release(nint fence) => Released.Add(fence);

        internal void Complete(nint fence)
        {
            _completed[fence] = 1;
            _completion[fence].TrySetResult();
        }

        private void Fail(string operation)
        {
            if (Failure == operation && ++_operationAttempts == FailAt)
            {
                _primaryThrown = true;
                throw PrimaryError;
            }
        }
    }
}
