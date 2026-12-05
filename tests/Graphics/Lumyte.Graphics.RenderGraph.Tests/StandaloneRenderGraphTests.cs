using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Checks standalone author isolation and typed shader-data final state parity.</summary>
public sealed class StandaloneRenderGraphTests
{
    /// <summary>Shader-data imports use the same final synchronization and retirement path as other outputs.</summary>
    [Fact]
    public void ShaderDataFinalScopePreservesBorrowedAllocation()
    {
        using var native = new ExactShaderDataBuffer();
        using var graph = new RenderGraph(new TestDevice());
        var artifact = ShaderArtifact.PackTarget(ShaderTarget.Wgsl, ShaderStage.Compute, "main", "metadata", [1], "{}");
        RenderGraphShaderData<TestShaderData> data = graph.ImportShaderDataBuffer(native, artifact, default);
        var write = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyWrite);
        var read = new BarrierScope(PipelineStage.ComputeShader, ResourceAccess.ShaderRead);
        graph.AddPass("write", context => Assert.Same(native, context.GetShaderDataBuffer(data))).UseShaderDataBuffer(data, write, discard: true);
        graph.ExportShaderDataBuffer(data, read);
        using CompiledRenderGraph plan = graph.Compile();
        Assert.Equal(read, plan.GetFinalScope(data));
        using var commands = new RecordingCommands();
        plan.Record(commands);
        Assert.Same(native, plan.GetShaderDataBuffer(data));
        commands.Dispose();
    }

    /// <summary>Buffer retention is idempotent and an explicit export declares HostRead.</summary>
    [Fact]
    public void BufferOutputRootsOnlyItsLiveWriter()
    {
        using var graph = new RenderGraph(new TestDevice());
        var description = new BufferDesc<uint> { Count = 4, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback };
        RenderGraphBuffer<uint> output = graph.CreateBuffer(description);
        RenderGraphBuffer<uint> unused = graph.CreateBuffer(description);
        var write = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyWrite);
        graph.AddPass("live", _ => { }).UseBuffer(output, write, discard: true);
        graph.AddPass("dead", _ => { }).UseBuffer(unused, write, discard: true);
        graph.MarkOutput(output);
        graph.MarkOutput(output);
        graph.ExportBuffer(output, new(PipelineStage.Host, ResourceAccess.HostRead));
        using CompiledRenderGraph plan = graph.Compile();
        Assert.Equal(["live"], plan.PassNames);
        Assert.Equal(["dead"], plan.CulledPassNames);
        Assert.Equal(new(PipelineStage.Host, ResourceAccess.HostRead), plan.GetFinalScope(output));
        using var commands = new RecordingCommands();
        plan.Record(commands);
        Assert.Equal(4UL, plan.GetBuffer(output).Count);
        commands.Dispose();
    }

    /// <summary>Foreign handles are rejected and a compiled author cannot mutate its pass declarations.</summary>
    [Fact]
    public void ForeignResourcesAndClosedAuthorsAreRejected()
    {
        using var graph = new RenderGraph(new TestDevice());
        using var other = new RenderGraph(new TestDevice());
        RenderGraphBuffer<uint> buffer = graph.CreateBuffer(new BufferDesc<uint> { Count = 4, Usage = BufferUsage.CopyDestination });
        StandaloneRenderGraphPass pass = other.AddPass("other", _ => { });
        Assert.Throws<ArgumentException>(() => pass.UseBuffer(buffer, new(PipelineStage.Copy, ResourceAccess.CopyWrite)));
        pass.KeepAlive();
        using CompiledRenderGraph plan = other.Compile();
        Assert.Throws<ObjectDisposedException>(() => pass.KeepAlive());
        Assert.Throws<ObjectDisposedException>(() => other.Compile());
    }

    private sealed class ExactShaderDataBuffer : IGraphicsShaderDataBuffer<TestShaderData>
    {
        public ulong Count => 4;

        public ulong SizeInBytes => Count * ShaderElementStrideInBytes;

        public ulong ShaderElementStrideInBytes => (ulong)TestShaderData.TransferSize;

        public MemoryPreference Memory => MemoryPreference.Automatic;

        public bool IsMapped => false;

        public void CopyFrom(ReadOnlySpan<TestShaderData> source, ulong elementOffset = 0) => throw new NotSupportedException();

        public ValueTask MapAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public void Unmap() => throw new NotSupportedException();

        public ShaderDataSlice<TestShaderData> SliceElements(ulong offset, ulong count) => new(this, offset, count);

        public void Dispose()
        {
        }
    }
}
