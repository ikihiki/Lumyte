using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Aggregates ordinary typed drawing components into an unbound reusable definition.</summary>
internal sealed partial class DrawingPipelineTemplate2D : IDisposable
{
    private DrawingPipelineTemplate2D(GraphicsInputStage<DrawingFrameInput2D, DrawInput> inputStage, GraphicsPipelineTemplate<DrawingFrameInput2D, DrawOutput> template)
    {
        InputStage = inputStage;
        Template = template;
    }

    /// <summary>Gets the contract-bearing typed acquisition component.</summary>
    public GraphicsInputStage<DrawingFrameInput2D, DrawInput> InputStage { get; }

    /// <summary>Gets the ordinary reusable typed template admitted with one explicit frame value.</summary>
    public GraphicsPipelineTemplate<DrawingFrameInput2D, DrawOutput> Template { get; }

    /// <summary>Declares builtin drawing with fixed topology before final graphics culling.</summary>
    /// <param name="list">The source drawing recording, borrowed only during compilation.</param>
    /// <param name="target">The fixed target geometry and attachment contract.</param>
    /// <param name="capabilities">The immutable device capability schema.</param>
    /// <param name="cancellationToken">Cancels compilation before native preparation.</param>
    /// <param name="inputDiscovered">Visits borrowed source views in slot order during compilation only; never retained.</param>
    /// <returns>A graphics-specific reusable definition containing no native owner or frame handles.</returns>
    public static DrawingPipelineTemplate2D Compile(DrawList2D list, DrawingTargetInfo2D target, DeviceCaps capabilities, CancellationToken cancellationToken = default, Action<int, IGraphicsTextureView>? inputDiscovered = null)
    {
        GraphicsInputStage<DrawingFrameInput2D, DrawInput> stage = DrawingStages.InputStage(list, target, capabilities, cancellationToken, inputDiscovered);
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsValue<DrawInput> input = author.Input(stage);
        GraphicsValue<DrawOutput> output = Declare(author, input);
        return new(stage, author.Compile<DrawingFrameInput2D, DrawOutput>(output));
    }

    /// <summary>Connects ordinary preparation, transfer and draw subpipelines to the given typed input.</summary>
    /// <param name="builder">The common definition author.</param>
    /// <param name="input">The exact drawing acquisition edge.</param>
    /// <returns>The typed logical output.</returns>
    public static GraphicsValue<DrawOutput> Declare(GraphicsPipelineTemplateBuilder builder, GraphicsValue<DrawInput> input)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (DrawingStages.TryDeclareLayers(builder, input, out GraphicsValue<DrawOutput> layered))
        {
            return layered;
        }

        GraphicsResourceValue<IGraphicsTexture> target = DrawingStages.Target(input);
        GraphicsValue<PreparedDraw> prepared = builder.SubPipeline("drawing2d.prepare", input, child =>
        {
            GraphicsValue<GeometryDraw> geometry = child.Stage("drawing2d.geometry", child.Input, DrawingStages.BuildGeometry);
            GraphicsValue<ReferencedDraw> references = child.Stage("drawing2d.references", geometry, DrawingStages.ResolveReferences);
            return child.StageAsync("drawing2d.pack", references, DrawingStages.PrepareUploadAsync);
        });
        return builder.SubPipeline("drawing2d.record", prepared, child =>
        {
            GraphicsValue<TransferredDraw> transferred = child.Stage("drawing2d.upload", child.Input, DrawingStages.Transfer);
            return child.Stage("drawing2d.draw", transferred, DrawingStages.Draw2D(target));
        });
    }

    /// <summary>Closes new admissions without invalidating already-admitted consumers.</summary>
    public void Dispose() => Template.Dispose();
}
