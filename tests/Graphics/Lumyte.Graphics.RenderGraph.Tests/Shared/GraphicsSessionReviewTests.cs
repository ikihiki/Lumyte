using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Regressions for partial reset and nonexecuting CPU history declarations.</summary>
public sealed partial class GraphicsSessionReviewTests
{
    private static GraphicsPipelineTemplate<GraphicsStateInput<int>, int> CreateTemplate(GraphicsHistoryTextureSlot history, TextureDesc description, List<TestTexture> targets, List<bool> reads, bool cpuOnly)
    {
        var descriptor = GraphicsResourceDescriptor.Texture(description);
        var native = new GraphicsNativeResourceField<GraphicsStateInput<int>, IGraphicsTexture>(
            "target",
            descriptor,
            frame =>
        {
            reads.Add(frame.State.Read(history).HasValue);
            var texture = (TestTexture)frame.State.WriteTarget(history).Texture;
            targets.Add(texture);
            return texture;
        },
            frame => new(frame.State.WriteTarget(history).State, frame.State.WriteTarget(history).Scope));
        var field = new GraphicsResourceField<Payload, IGraphicsTexture>("image", descriptor, value => value.Image);
        var shape = new GraphicsShape<Payload>([field]);
        var root = new GraphicsStageContract<GraphicsStateInput<int>, Payload>(new([native]), shape, [new(field, GraphicsResourceSource.Field(native))], [], GraphicsStageEffects.None, inputProjection: projection => new(projection.Resource(native)));
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsValue<Payload> input = author.Input(new GraphicsInputStage<GraphicsStateInput<int>, Payload>(root));
        var write = new GraphicsStageContract<Payload, int>(shape, new([]), [], [new(field, GraphicsAccessKind.Write, TextureState.CopyDestination, new(PipelineStage.Copy, ResourceAccess.CopyWrite), GraphicsResourceRange.Whole, discard: true)], GraphicsStageEffects.Observable);
        GraphicsValue<int> output = cpuOnly
            ? author.Stage("cpu", input, new GraphicsCpuStage<Payload, int>(write, (_, _) => 0))
            : author.Stage("record", input, new GraphicsRecordingStage<Payload, int>(write, (_, _) => 0));
        return author.Compile<GraphicsStateInput<int>, int>(output);
    }

    private sealed record Payload(GraphicsResourceValue<IGraphicsTexture> Image);
}
