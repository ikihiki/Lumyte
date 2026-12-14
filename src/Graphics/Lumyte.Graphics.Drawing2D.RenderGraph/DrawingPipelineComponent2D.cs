using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>An immutable drawing component composition, independent of commands, devices and retained assets.</summary>
public sealed class DrawingPipelineComponent2D
{
    /// <summary>Initializes a new instance of the <see cref="DrawingPipelineComponent2D"/> class.</summary>
    /// <param name="compose">Declares the ordered stages for one selected recording or command run.</param>
    public DrawingPipelineComponent2D(Func<GraphicsPipelineTemplateBuilder, GraphicsValue<DrawInput>, GraphicsValue<DrawOutput>> compose)
    {
        ArgumentNullException.ThrowIfNull(compose);
        Compose = (builder, input, _) => compose(builder, input);
        CreateSceneState = (owner, _) => new DrawingRetainedSceneState(owner, Compose);
    }

    internal DrawingPipelineComponent2D(Func<GraphicsPipelineTemplateBuilder, GraphicsValue<DrawInput>, IReadOnlyList<DrawingCommand2D>, GraphicsValue<DrawOutput>> compose)
    {
        Compose = compose;
        CreateSceneState = (owner, _) => new DrawingRetainedSceneState(owner, Compose);
    }

    internal DrawingPipelineComponent2D(Func<GraphicsRendererStorage, IDrawingSceneComponentState2D> createSceneState)
    {
        Compose = (builder, input, _) => DrawingPipelineBuilder2D.Standard(builder, input);
        CreateSceneState = (owner, _) => createSceneState(owner);
        RequiresSceneAdmission = true;
    }

    internal DrawingPipelineComponent2D(Func<GraphicsRendererStorage, DrawingComponentPolicy2D, IDrawingSceneComponentState2D> createSceneState)
    {
        Compose = (builder, input, _) => DrawingPipelineBuilder2D.Standard(builder, input);
        CreateSceneState = createSceneState;
        RequiresSceneAdmission = true;
    }

    internal Func<GraphicsPipelineTemplateBuilder, GraphicsValue<DrawInput>, IReadOnlyList<DrawingCommand2D>, GraphicsValue<DrawOutput>> Compose { get; }

    internal Func<GraphicsRendererStorage, DrawingComponentPolicy2D, IDrawingSceneComponentState2D> CreateSceneState { get; }

    internal bool RequiresSceneAdmission { get; }
}
