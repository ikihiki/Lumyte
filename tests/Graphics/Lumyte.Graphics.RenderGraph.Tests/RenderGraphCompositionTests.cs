using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Checks compile modes and reusable composition through the single public author.</summary>
public sealed class RenderGraphCompositionTests
{
    /// <summary>Wrong native operations do not mutate or close a device-free author.</summary>
    [Fact]
    public void DeviceFreeAuthorRejectsNativeCaptureBeforeMutation()
    {
        using var graph = new RenderGraph();
        using var buffer = new TestBuffer();
        Assert.Throws<InvalidOperationException>(() => graph.ImportBuffer(buffer, default));
        Assert.Throws<InvalidOperationException>(() => graph.Compile());
        RenderGraphBuffer<uint> input = graph.InputBuffer(new BufferDesc<uint> { Count = 16, Usage = buffer.Usage, Memory = buffer.Memory });
        var descriptor = GraphicsResourceDescriptor.Buffer(input.Description);
        var native = new GraphicsNativeResourceField<IGraphicsBuffer<uint>, IGraphicsBuffer<uint>>("source", descriptor, frame => frame, _ => new(TextureState.Undefined, default));
        GraphicsResourceField<GraphicsResourceValue<IGraphicsBuffer<uint>>, IGraphicsBuffer<uint>> field = graph.BufferField<GraphicsResourceValue<IGraphicsBuffer<uint>>, uint>(input, value => value);
        var contract = new GraphicsStageContract<IGraphicsBuffer<uint>, GraphicsResourceValue<IGraphicsBuffer<uint>>>(new([native]), new([field]), [new(field, GraphicsResourceSource.Field(native))], [], GraphicsStageEffects.None, inputProjection: projection => projection.Resource(native));
        graph.AddPass("observe", _ => { }).KeepAlive();
        using GraphicsPipelineTemplate<IGraphicsBuffer<uint>, RenderGraphOutput> template = graph.CompileToTemplate(new GraphicsInputStage<IGraphicsBuffer<uint>, GraphicsResourceValue<IGraphicsBuffer<uint>>>(contract));
        for (int frame = 0; frame < 2; frame++)
        {
            using var execution = new GraphicsPipelineBuilder();
            GraphicsPipelineTemplateInstance instance = execution.Invoke(template, buffer);
            Assert.NotNull(instance.Buffer(input));
            using CompiledGraphicsPipeline plan = execution.Compile();
            using var commands = new RecordingCommands();
            plan.Record(commands);
            commands.Dispose();
        }
    }

    /// <summary>A device-backed author rejects symbolic acquisition and template compilation without being consumed.</summary>
    [Fact]
    public void StandaloneAuthorRejectsReusableModeBeforeMutation()
    {
        using var graph = new RenderGraph(new TestDevice());
        Assert.Throws<InvalidOperationException>(() => graph.InputBuffer(new BufferDesc<uint> { Count = 4, Usage = BufferUsage.CopySource }));
        var shape = new GraphicsShape<int>([]);
        var contract = new GraphicsStageContract<int, int>(shape, shape, [], [], GraphicsStageEffects.None, inputProjection: _ => 0);
        Assert.Throws<InvalidOperationException>(() => graph.CompileToTemplate(new GraphicsInputStage<int, int>(contract)));
        graph.AddPass("still-open", _ => { }).KeepAlive();
        using CompiledRenderGraph plan = graph.Compile();
        Assert.Equal(["still-open"], plan.PassNames);
    }

    /// <summary>Null preflight does not consume the author, but actual compile validation failures do.</summary>
    [Fact]
    public void NullStageAndInvalidContractHaveDistinctConsumptionBoundaries()
    {
        using var graph = new RenderGraph();
        Assert.Throws<ArgumentNullException>(() => graph.CompileToTemplate<int, int>(null!));
        graph.InputBuffer(new BufferDesc<uint> { Count = 4, Usage = BufferUsage.CopySource });
        var shape = new GraphicsShape<int>([]);
        var contract = new GraphicsStageContract<int, int>(shape, shape, [], [], GraphicsStageEffects.None, inputProjection: _ => 0);
        Assert.Throws<ArgumentException>(() => graph.CompileToTemplate(new GraphicsInputStage<int, int>(contract)));
        Assert.Throws<ObjectDisposedException>(() => graph.CreateBuffer(new BufferDesc<uint> { Count = 4, Usage = BufferUsage.CopyDestination }));
    }
}
