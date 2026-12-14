using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Compiles layered recordings to the same unbound typed template and shared execution engine.</summary>
internal sealed partial class DrawingPipelineTemplate2D
{
    /// <summary>Copies finite layer topology and connects ordinary typed drawing and effect components.</summary>
    /// <param name="list">The layered recording borrowed during compilation only.</param>
    /// <param name="target">The fixed target geometry.</param>
    /// <param name="capabilities">The immutable device capability schema.</param>
    /// <param name="cancellationToken">Cancellation before native preparation.</param>
    /// <param name="inputDiscovered">Visits borrowed images during compilation in fixed frame order.</param>
    /// <returns>A reusable unbound typed definition.</returns>
    public static DrawingPipelineTemplate2D Compile(RenderGraphDrawList2D list, DrawingTargetInfo2D target, DeviceCaps capabilities, CancellationToken cancellationToken = default, Action<int, IGraphicsTextureView>? inputDiscovered = null)
    {
        GraphicsInputStage<DrawingFrameInput2D, DrawInput> stage = DrawingStages.InputStage(list, target, capabilities, cancellationToken, inputDiscovered);
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsValue<DrawOutput> output = Declare(author, author.Input(stage));
        return new(stage, author.Compile<DrawingFrameInput2D, DrawOutput>(output));
    }
}
