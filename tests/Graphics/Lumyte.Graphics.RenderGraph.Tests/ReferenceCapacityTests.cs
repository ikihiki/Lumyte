using System.Buffers.Binary;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Checks that reference-bearing storage keeps capacity independently of active array length.</summary>
public sealed class ReferenceCapacityTests
{
    /// <summary>Shrink and regrowth reuse native buffers; only a new high-water count reallocates.</summary>
    [Fact]
    public void ReferenceArraysReuseHighWaterCapacity()
    {
        byte[] code = new byte[20];
        BinaryPrimitives.WriteUInt32LittleEndian(code, 0x07230203);
        var artifact = ShaderArtifact.PackTarget(ShaderTarget.SpirV, ShaderStage.Compute, "main", "capacity-test", code, "{}");
        var device = new LinkDevice();
        long reserved = 0;
        var storage = new GraphicsRendererStorage(bytes => reserved += bytes, bytes => reserved -= bytes);
        var allocations = new List<IDisposable>();
        Assert.Equal(1, ConsumerLink.ReferenceCount);
        foreach (ulong active in new ulong[] { 8, 4, 7, 9, 3, 9 })
        {
            storage.Begin();
            GraphicsOwnedAllocation slot = storage.ShaderData<ConsumerLink>(artifact, active, MemoryPreference.Automatic);
            allocations.Add(slot.Acquire(device));
        }

        Assert.Equal(new ulong[] { 8, 9 }, device.Created);
        Assert.Same(allocations[0], allocations[1]);
        Assert.Same(allocations[0], allocations[2]);
        Assert.NotSame(allocations[0], allocations[3]);
        Assert.Same(allocations[3], allocations[4]);
        Assert.Same(allocations[3], allocations[5]);
        storage.Release();
        Assert.Equal(0, reserved);
    }

    private sealed class LinkDevice : TestDevice
    {
        internal List<ulong> Created { get; } = [];

        public override IGraphicsShaderDataBuffer<T> CreateShaderDataBuffer<T>(ShaderArtifact artifact, ulong count, MemoryPreference memory = MemoryPreference.Automatic)
        {
            Created.Add(count);
            return (IGraphicsShaderDataBuffer<T>)(object)new ConsumerLinkBuffer(artifact, count, memory);
        }
    }
}
