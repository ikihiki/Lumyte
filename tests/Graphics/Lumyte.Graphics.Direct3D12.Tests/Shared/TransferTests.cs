using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Direct3D12.Tests;

/// <summary>Exercises actual WARP allocations, GPU transfers and public validation.</summary>
[Trait("Execution", "Integration")]
public sealed partial class TransferTests
{
    private static IGraphicsBuffer<byte> Create(IGraphicDevice device, MemoryPreference memory) => device.CreateBuffer(new BufferDesc<byte>
    {
        Count = 300,
        Memory = memory,
        Usage = memory == MemoryPreference.Upload ? BufferUsage.CopySource : memory == MemoryPreference.Readback ? BufferUsage.CopyDestination : BufferUsage.CopySource | BufferUsage.CopyDestination,
    });

    private static BufferBarrierDesc<byte> Barrier(IGraphicsBuffer<byte> buffer, ResourceAccess before, ResourceAccess after) => new()
    {
        Buffer = buffer.SliceElements(0, buffer.Count),
        Before = new(before == ResourceAccess.None ? PipelineStage.None : PipelineStage.Copy, before),
        After = new(PipelineStage.Copy, after),
    };
}
