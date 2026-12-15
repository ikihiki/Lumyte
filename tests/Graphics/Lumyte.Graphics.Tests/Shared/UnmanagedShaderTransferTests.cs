using System.Numerics;
using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Samples;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Exercises ordinary nonpartial unmanaged values without a transfer interface.</summary>
public sealed partial class UnmanagedShaderTransferTests
{
    private static async Task TransferExternalElementsAsync(IGraphicDevice device)
    {
        var artifact = ShaderArtifact.LoadEmbedded(typeof(BindingVector).Assembly, "Lumyte.Shaders.binding-layout.lshader");
        using IGraphicsBuffer<Vector3> upload = device.CreateShaderDataBuffer<Vector3>(artifact, 2, MemoryPreference.Upload);
        using IGraphicsBuffer<Vector3> storage = device.CreateShaderDataBuffer<Vector3>(artifact, 2, usage: BufferUsage.CopyDestination | BufferUsage.CopySource | BufferUsage.ShaderRead);
        using IGraphicsBuffer<Vector3> readback = device.CreateBuffer<Vector3>(new() { Count = 2, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        Vector3[] values = [new(11, 12, 13), new(21, 22, 23)];
        byte[] expected = MemoryMarshal.AsBytes(values.AsSpan()).ToArray();
        Assert.Equal(12UL, storage.Layout.ElementStrideInBytes);
        Assert.Equal(24UL, storage.SizeInBytes);
        Assert.False(storage is IShaderDataSource);
        await upload.MapAsync();
        upload.CopyFrom(values);
        values.AsSpan().Clear();
        upload.Unmap();
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        commands.Barrier(new BufferBarrierDesc<Vector3> { Buffer = upload.SliceElements(0, 2), Before = new(PipelineStage.Host, ResourceAccess.HostWrite), After = new(PipelineStage.Copy, ResourceAccess.CopyRead) });
        commands.CopyBuffer(upload.SliceElements(0, 2), storage.SliceElements(0, 2));
        commands.Barrier(new BufferBarrierDesc<Vector3> { Buffer = storage.SliceElements(0, 2), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.Copy, ResourceAccess.CopyRead) });
        commands.CopyBuffer(storage.SliceElements(0, 2), readback.SliceElements(0, 2));
        commands.Barrier(new BufferBarrierDesc<Vector3> { Buffer = readback.SliceElements(0, 2), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.Host, ResourceAccess.HostRead) });
        commands.Finish();
        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
        await submission.WaitAsync();
        await readback.MapAsync();
        readback.CopyTo(values);
        readback.Unmap();
        Assert.Equal(expected, MemoryMarshal.AsBytes(values.AsSpan()).ToArray());
    }

    [StructLayout(LayoutKind.Explicit, Size = 32)]
    private struct PaddedValue
    {
        [FieldOffset(0)]
        public uint Header;

        [FieldOffset(8)]
        public Vector3 Position;

        [FieldOffset(24)]
        public uint Tail;
    }

    private sealed class CaptureEncoder : IComputeEncoder
    {
        public TestRootOwner? Root { get; private set; }

        public TestRootStorage? Storage { get; private set; }

        public void SetArguments<T>(in T arguments)
            where T : struct, IShaderArguments => throw new InvalidOperationException("The numeric path must not call an interface serializer.");

        public void SetArguments<T>(in T arguments, string rootParameter = "arguments", string? shaderTypeName = null)
            where T : unmanaged => Root = TestShaderTransfer.CreateUnmanaged(in arguments, rootParameter, shaderTypeName, size => Storage = new TestRootStorage(size));

        public void SetArgumentValidation(Func<IShaderReferenceMetadata, Action<IReadOnlyCollection<IShaderReference>>?>? prepare)
        {
        }

        public void SetArgumentTable(IArgumentTable table) => throw new NotSupportedException();

        public void SetPipeline(IGraphicsComputePipeline pipeline) => throw new NotSupportedException();

        public void Dispatch(uint groupCountX, uint groupCountY = 1, uint groupCountZ = 1) => throw new NotSupportedException();

        public void DispatchIndirect(BufferSlice<DispatchIndirectArguments> arguments) => throw new NotSupportedException();

        public void End() => throw new NotSupportedException();
    }
}
