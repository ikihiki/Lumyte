using Xunit;

namespace Lumyte.Graphics.Direct3D12.Tests;

/// <summary>Checks mesh admission without loading a Windows driver.</summary>
[Trait("Execution", "Integration")]
public sealed partial class MeshPipelineTests
{
    private sealed class FakeQueueDriver : IDirect3D12QueueDriver
    {
        public void CreateFence(Direct3D12Device owner, out nint fence) => fence = 0;

        public void Wait(Direct3D12Device owner, nint fence, ulong value) => throw new NotSupportedException();

        public void Signal(Direct3D12Device owner, nint fence, ulong value) => throw new NotSupportedException();

        public void Execute(Direct3D12Device owner, ReadOnlySpan<nint> commands) => throw new NotSupportedException();

        public void SignalCompletion(Direct3D12Device owner, nint fence) => throw new NotSupportedException();

        public ulong Completed(nint fence) => 0;

        public int DeviceRemoved(Direct3D12Device owner) => 0;

        public Task WaitForCompletion(Direct3D12Device owner, nint fence) => throw new NotSupportedException();

        public void Release(nint fence)
        {
        }
    }
}
