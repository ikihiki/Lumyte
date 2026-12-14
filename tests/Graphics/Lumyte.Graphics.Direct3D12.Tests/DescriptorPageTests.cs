using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Shaders;
using Xunit;

namespace Lumyte.Graphics.Direct3D12.Tests;

/// <summary>Checks independent GPU results after table allocations cross shared heap pages.</summary>
[Trait("Execution", "Integration")]
public sealed class DescriptorPageTests
{
    /// <summary>Distinct tables keep separate slots across pages and command leases retain disposed table allocations.</summary>
    /// <returns>The real-device alternating-source comparison across page boundaries.</returns>
    [AgilityFact]
    [Trait("Execution", "Gpu")]
    public async Task PageRolloverKeepsRecordedBindingsAsync()
    {
        const int Count = 258;
        const string Source = """
            #include "lumyte.slang"
            struct PagingRoot { uint Index; };
            ConstantBuffer<PagingRoot> arguments;
            [shader("compute")] [numthreads(1,1,1)]
            void main()
            {
                GpuBufferRef<uint> source;
                source.Id=0; source.Offset=0; source.Count=1; source.Reserved=0;
                GpuRWBufferRef<uint> output;
                output.Id=1; output.Offset=0; output.Count=258; output.Reserved=0;
                output.Store(arguments.Index,source.Load(0));
            }
            """;
        ShaderArtifact artifact = await new SlangShaderCompiler().CompileAsync(new() { Source = Source, Target = ShaderTarget.Dxil });
        using var device = Direct3D12Device.Create(new() { EnableDebugLayer = true });
        using IGraphicsShader shader = device.CreateShader(artifact);
        using IGraphicsComputePipeline pipeline = device.CreateComputePipeline(new() { ComputeShader = shader });
        using IGraphicsBuffer<uint> first = device.CreateBuffer<uint>(new() { Count = 1, Usage = BufferUsage.ShaderRead, Memory = MemoryPreference.Upload });
        using IGraphicsBuffer<uint> second = device.CreateBuffer<uint>(new() { Count = 1, Usage = BufferUsage.ShaderRead, Memory = MemoryPreference.Upload });
        await first.MapAsync();
        first.CopyFrom(new uint[] { 0x12345678 });
        first.Unmap();
        await second.MapAsync();
        second.CopyFrom(new uint[] { 0x87654321 });
        second.Unmap();
        using IGraphicsBuffer<uint> output = device.CreateBuffer<uint>(new() { Count = Count, Usage = BufferUsage.ShaderWrite | BufferUsage.CopySource });
        using IGraphicsBuffer<uint> readback = device.CreateBuffer<uint>(new() { Count = Count, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        commands.Barrier(new BufferBarrierDesc<uint> { Buffer = output.SliceElements(0, Count), Before = default, After = new(PipelineStage.ComputeShader, ResourceAccess.ShaderWrite) });
        IComputeEncoder encoder = commands.BeginComputePass(new());
        encoder.SetPipeline(pipeline);
        for (uint index = 0; index < Count; index++)
        {
            using IArgumentTable table = device.CreateArgumentTable(new() { BufferCapacity = 2 });
            table.WriteBuffer(1, output.SliceElements(0, Count), ShaderBufferAccess.ReadWrite);
            table.WriteBuffer(0, first.SliceElements(0, 1));
            var nativeTable = (Direct3D12ArgumentTable)table;
            Direct3D12ShaderBinding stable = nativeTable.GetBinding(nativeTable.SnapshotRegistrations());
            table.ReleaseBuffer(0);
            table.WriteBuffer(0, (index % 2 == 0 ? first : second).SliceElements(0, 1));
            Assert.Same(stable, nativeTable.GetBinding(nativeTable.SnapshotRegistrations()));
            encoder.SetArgumentTable(table);
            var root = new PagingRoot { Index = index };
            encoder.SetArguments(in root, shaderTypeName: "PagingRoot");
            encoder.Dispatch(1);
        }

        Assert.Equal(Count, device.ArgumentStatistics.BindingsBuilt);
        encoder.End();
        commands.Barrier(new BufferBarrierDesc<uint> { Buffer = output.SliceElements(0, Count), Before = new(PipelineStage.ComputeShader, ResourceAccess.ShaderWrite), After = new(PipelineStage.Copy, ResourceAccess.CopyRead) });
        commands.CopyBuffer(output.SliceElements(0, Count), readback.SliceElements(0, Count));
        commands.Finish();
        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
        await submission.WaitAsync();
        await readback.MapAsync();
        uint[] actual = new uint[Count];
        readback.CopyTo(actual);
        readback.Unmap();
        Assert.Equal(Enumerable.Range(0, Count).Select(index => index % 2 == 0 ? 0x12345678u : 0x87654321u), actual);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct PagingRoot
    {
        public uint Index;
    }
}
