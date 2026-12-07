using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Checks retained native storage and declared capacity through public session APIs.</summary>
public sealed class GraphicsSessionStorageTests
{
    /// <summary>Reuses compatible automatic and Upload allocations without inheriting invocation handles.</summary>
    /// <param name="memory">The storage memory purpose.</param>
    /// <param name="usage">The allowed buffer usage.</param>
    /// <param name="stages">The write stage.</param>
    /// <param name="access">The declared write access.</param>
    /// <returns>The asynchronous verification.</returns>
    [Theory]
    [InlineData(MemoryPreference.Automatic, BufferUsage.CopyDestination, PipelineStage.Copy, ResourceAccess.CopyWrite)]
    [InlineData(MemoryPreference.Upload, BufferUsage.CopySource, PipelineStage.Host, ResourceAccess.HostWrite)]
    public async Task BufferAndUploadIdentitiesSurviveSerialExecutionsAsync(MemoryPreference memory, BufferUsage usage, PipelineStage stages, ResourceAccess access)
    {
        var device = new TestDevice();
        var descriptor = GraphicsResourceDescriptor.Buffer(new BufferDesc<uint> { Count = 8, Usage = usage, Memory = memory });
        var field = new GraphicsResourceField<BufferPayload, IGraphicsBuffer<uint>>("buffer", descriptor, value => value.Buffer);
        var author = new GraphicsPipelineTemplateBuilder();
        var shape = new GraphicsShape<int>([]);
        var root = new GraphicsStageContract<GraphicsStateInput<int>, int>(new([]), shape, [], [], GraphicsStageEffects.None, inputProjection: _ => 0);
        GraphicsValue<int> input = author.Input(new GraphicsInputStage<GraphicsStateInput<int>, int>(root));
        var contract = new GraphicsStageContract<int, BufferPayload>(shape, new([field]), [new(field, GraphicsResourceSource.Allocation(descriptor))], [new(field, GraphicsAccessKind.Write, TextureState.Undefined, new(stages, access), GraphicsResourceRange.Whole, discard: true)], GraphicsStageEffects.None);
        var actual = new List<IGraphicsBuffer<uint>>();
        GraphicsValue<BufferPayload> output = author.Stage("write", input, new GraphicsRecordingStage<int, BufferPayload>(contract, (context, _) =>
        {
            GraphicsResourceValue<IGraphicsBuffer<uint>> buffer = context.Output(field);
            actual.Add(context.Resolve(buffer));
            return new(buffer);
        }));
        using GraphicsPipelineTemplate<GraphicsStateInput<int>, BufferPayload> template = author.Compile<GraphicsStateInput<int>, BufferPayload>(output);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        for (int i = 0; i < 3; i++)
        {
            using var commands = new RecordingCommands();
            await session.RecordAsync(template, i, commands);
        }

        Assert.Equal(1, device.Buffers);
        Assert.All(actual, allocation => Assert.Same(actual[0], allocation));
        Assert.DoesNotContain("buffer", device.Lifetime);
        await session.ResetAsync();
        Assert.Single(device.Lifetime, item => item == "buffer");
    }

    /// <summary>Reserves both storage bytes and metadata before creating a native allocation.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Fact]
    public async Task MetadataAndStorageAreReservedBeforeAllocationAsync()
    {
        var device = new TestDevice();
        var descriptor = GraphicsResourceDescriptor.Buffer(new BufferDesc<uint> { Count = 8, Usage = BufferUsage.CopyDestination });
        var field = new GraphicsResourceField<BufferPayload, IGraphicsBuffer<uint>>("buffer", descriptor, value => value.Buffer);
        var author = new GraphicsPipelineTemplateBuilder();
        var shape = new GraphicsShape<int>([]);
        var root = new GraphicsStageContract<GraphicsStateInput<int>, int>(new([]), shape, [], [], GraphicsStageEffects.None, inputProjection: _ => 0);
        GraphicsValue<int> input = author.Input(new GraphicsInputStage<GraphicsStateInput<int>, int>(root));
        var contract = new GraphicsStageContract<int, BufferPayload>(shape, new([field]), [new(field, GraphicsResourceSource.Allocation(descriptor))], [new(field, GraphicsAccessKind.Write, TextureState.Undefined, new(PipelineStage.Copy, ResourceAccess.CopyWrite), GraphicsResourceRange.Whole, discard: true)], GraphicsStageEffects.None);
        GraphicsValue<BufferPayload> output = author.Stage("write", input, new GraphicsRecordingStage<int, BufferPayload>(contract, (context, _) => new(context.Output(field))));
        using GraphicsPipelineTemplate<GraphicsStateInput<int>, BufferPayload> template = author.Compile<GraphicsStateInput<int>, BufferPayload>(output);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new() { MaxResidentBytes = 159 });
        using var commands = new RecordingCommands();
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.RecordAsync(template, 0, commands).AsTask());
        Assert.Equal(0, device.Buffers);
    }

    private sealed record BufferPayload(GraphicsResourceValue<IGraphicsBuffer<uint>> Buffer);
}
