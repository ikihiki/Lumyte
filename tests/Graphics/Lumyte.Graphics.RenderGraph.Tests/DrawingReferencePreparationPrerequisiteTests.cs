using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Checks the fixed-reference-before-upload ordering required by typed Drawing2D preparation.</summary>
public sealed class DrawingReferencePreparationPrerequisiteTests
{
    /// <summary>Obtaining an opaque table reference before a later GPU upload must not read GPU contents.</summary>
    [Fact]
    public void ReferencePreparationDoesNotReadUninitializedGpuContents()
    {
        var descriptor = GraphicsResourceDescriptor.Buffer(new BufferDesc<uint> { Count = 1, Usage = BufferUsage.CopyDestination | BufferUsage.ShaderRead });
        var field = new GraphicsResourceField<Storage, IGraphicsBuffer<uint>>("data", descriptor, value => value.Buffer);
        var empty = new GraphicsShape<int>([]);
        var shape = new GraphicsShape<Storage>([field]);
        var root = new GraphicsStageContract<int, int>(empty, empty, [], [], GraphicsStageEffects.None, inputProjection: _ => 0);
        var allocate = new GraphicsStageContract<int, Storage>(empty, shape, [new(field, GraphicsResourceSource.Allocation(descriptor))], [], GraphicsStageEffects.None);
        GraphicsResourceOrigin[] inherited = [new(field, GraphicsResourceSource.Field(field))];
        var references = new GraphicsStageContract<Storage, Storage>(shape, shape, inherited, [new(field, GraphicsAccessKind.Read, TextureState.Undefined, new(PipelineStage.FragmentShader, ResourceAccess.ShaderRead), GraphicsResourceRange.Whole)], GraphicsStageEffects.None, references: [GraphicsReferenceRequirement.Buffer(field, 0, 1)]);
        var write = new GraphicsStageContract<Storage, Storage>(shape, shape, inherited, [new(field, GraphicsAccessKind.Write, TextureState.Undefined, new(PipelineStage.Copy, ResourceAccess.CopyWrite), GraphicsResourceRange.Whole, discard: true)], GraphicsStageEffects.None);
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsValue<int> input = author.Input(new GraphicsInputStage<int, int>(root));
        GraphicsValue<Storage> allocated = author.Stage("geometry-allocations", input, new GraphicsCpuStage<int, Storage>(allocate, (context, _) => new(context.Output(field))));
        GraphicsValue<Storage> referenced = author.Stage("resolve-fixed-references", allocated, new GraphicsCpuStage<Storage, Storage>(references, (context, value) =>
        {
            _ = context.BufferReference(value.Buffer, 0, 1);
            return value;
        }));
        GraphicsValue<Storage> output = author.Stage("gpu-transfer-after-packing", referenced, new GraphicsRecordingStage<Storage, Storage>(write, (_, value) => value));
        using GraphicsPipelineTemplate<int, Storage> template = author.Compile<int, Storage>(output);
        using var execution = new GraphicsPipelineBuilder(new TestDevice());
        execution.Invoke(template, 0);
        using CompiledGraphicsPipeline plan = execution.Compile();
        Assert.Equal(new[] { "geometry-allocations", "resolve-fixed-references", "gpu-transfer-after-packing" }, plan.PassNames);
    }

    /// <summary>Actual GPU reads of uninitialized data remain invalid, even in a combined transfer/draw declaration.</summary>
    /// <param name="discard">Whether the combined declaration also promises discard.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CombinedTransferAndDrawCannotReplaceTwoAccessPhases(bool discard)
    {
        var descriptor = GraphicsResourceDescriptor.Buffer(new BufferDesc<uint> { Count = 1, Usage = BufferUsage.CopyDestination | BufferUsage.ShaderRead });
        var field = new GraphicsResourceField<Storage, IGraphicsBuffer<uint>>("data", descriptor, value => value.Buffer);
        var empty = new GraphicsShape<int>([]);
        var shape = new GraphicsShape<Storage>([field]);
        var root = new GraphicsStageContract<int, int>(empty, empty, [], [], GraphicsStageEffects.None, inputProjection: _ => 0);
        var allocation = new GraphicsStageContract<int, Storage>(empty, shape, [new(field, GraphicsResourceSource.Allocation(descriptor))], [], GraphicsStageEffects.None);
        GraphicsStageContract<Storage, Storage> Combined() => new(shape, shape, [new(field, GraphicsResourceSource.Field(field))], [new(field, GraphicsAccessKind.ReadWrite, TextureState.Undefined, new(PipelineStage.Copy | PipelineStage.FragmentShader, ResourceAccess.CopyWrite | ResourceAccess.ShaderRead), GraphicsResourceRange.Whole, discard: discard)], GraphicsStageEffects.None);
        if (discard)
        {
            Assert.Throws<ArgumentException>(() => Combined());
            return;
        }

        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsValue<int> input = author.Input(new GraphicsInputStage<int, int>(root));
        GraphicsValue<Storage> allocated = author.Stage("geometry", input, new GraphicsCpuStage<int, Storage>(allocation, (context, _) => new(context.Output(field))));
        GraphicsValue<Storage> output = author.Stage("combined-copy-and-draw", allocated, new GraphicsRecordingStage<Storage, Storage>(Combined(), (_, value) => value));
        using GraphicsPipelineTemplate<int, Storage> template = author.Compile<int, Storage>(output);
        using var execution = new GraphicsPipelineBuilder(new TestDevice());
        execution.Invoke(template, 0);
        Assert.Contains("reads uninitialized", Assert.Throws<InvalidOperationException>(() => execution.Compile()).Message);
    }

    /// <summary>An unused writable reference is metadata, not an observable write into borrowed GPU storage.</summary>
    [Fact]
    public void UnusedWritableCpuReferenceIsNotAnExternalWriteRoot()
    {
        var description = new BufferDesc<uint> { Count = 1, Usage = BufferUsage.ShaderWrite };
        var device = new TestDevice();
        using IGraphicsBuffer<uint> buffer = device.CreateBuffer(description);
        var descriptor = GraphicsResourceDescriptor.Buffer(description);
        var native = new GraphicsNativeResourceField<IGraphicsBuffer<uint>, IGraphicsBuffer<uint>>("native", descriptor, value => value, _ => new(TextureState.Undefined, default));
        var field = new GraphicsResourceField<Storage, IGraphicsBuffer<uint>>("data", descriptor, value => value.Buffer);
        var shape = new GraphicsShape<Storage>([field]);
        var root = new GraphicsStageContract<IGraphicsBuffer<uint>, Storage>(new([native]), shape, [new(field, GraphicsResourceSource.Field(native))], [], GraphicsStageEffects.None, inputProjection: projection => new(projection.Resource(native)));
        var references = new GraphicsStageContract<Storage, Storage>(shape, shape, [new(field, GraphicsResourceSource.Field(field))], [new(field, GraphicsAccessKind.Write, TextureState.Undefined, new(PipelineStage.FragmentShader, ResourceAccess.ShaderWrite), GraphicsResourceRange.Whole)], GraphicsStageEffects.None, references: [GraphicsReferenceRequirement.Buffer(field, 0, 1)]);
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsValue<Storage> input = author.Input(new GraphicsInputStage<IGraphicsBuffer<uint>, Storage>(root));
        GraphicsValue<Storage> output = author.Stage("unused-writable-reference", input, new GraphicsCpuStage<Storage, Storage>(references, (_, _) => throw new InvalidOperationException("culled metadata")));
        using GraphicsPipelineTemplate<IGraphicsBuffer<uint>, Storage> template = author.Compile<IGraphicsBuffer<uint>, Storage>(output);
        using var execution = new GraphicsPipelineBuilder(device);
        execution.Invoke(template, buffer, GraphicsOutputSelection.None);
        using CompiledGraphicsPipeline plan = execution.Compile();
        Assert.Empty(plan.PassNames);
    }

    private sealed record Storage(GraphicsResourceValue<IGraphicsBuffer<uint>> Buffer);
}
