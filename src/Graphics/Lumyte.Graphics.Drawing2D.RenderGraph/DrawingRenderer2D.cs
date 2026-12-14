using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.ImageEffects;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Binds immutable processing policy and isolated retained storage to one mandatory pipeline session.</summary>
public sealed partial class DrawingRenderer2D : IDisposable, IGraphicsPipelineDefinition<DrawingRecording2D>, IGraphicsSessionBoundDefinition
{
    private readonly DeviceCaps _capabilities;
    private readonly GraphicsPipelineSessionScope _scope;
    private readonly GraphicsRendererStorage _data;
    private readonly DrawingComponentPolicy2D _policy;

    internal DrawingRenderer2D(GraphicsPipelineSession session, DrawingComponentPolicy2D policy)
    {
        ArgumentNullException.ThrowIfNull(session);
        _scope = session.CreateScope();
        _data = _scope.Data;
        _capabilities = session.Capabilities;
        _policy = policy;
    }

    /// <inheritdoc/>
    GraphicsPipelineSessionScope IGraphicsSessionBoundDefinition.SessionScope => _scope;

    /// <summary>Snapshots commands and declares fresh preparation, transfer and drawing in the receiving run.</summary>
    /// <remarks>Resources and images remain borrowed through GPU completion and plan disposal. Selection is over the entire ordered recording, never an implicit reorder or split.</remarks>
    /// <param name="pipeline">The receiving common pipeline.</param>
    /// <param name="commands">Commands borrowed during this call only.</param>
    /// <param name="target">This admission's native destination and geometry.</param>
    /// <param name="resources">Borrowed per-run drawing services.</param>
    /// <param name="effectShaders">Borrowed optional effect services.</param>
    /// <param name="imageInput">Optional exact native image/state projection; omission requires sampled images.</param>
    /// <param name="cancellationToken">Cancellation during command analysis and subsequent run preparation.</param>
    public void AppendTo(GraphicsPipelineBuilder pipeline, DrawList2D commands, DrawingTarget2D target, DrawingPipelineResources2D resources, ImageEffectShaders? effectShaders = null, Func<IGraphicsTextureView, DrawingTextureInput2D>? imageInput = null, CancellationToken cancellationToken = default)
        => Append(pipeline, commands, null, target, resources, effectShaders, imageInput, cancellationToken);

    /// <summary>Snapshots a layered recording and declares fresh shared-run preparation and drawing.</summary>
    /// <param name="pipeline">The receiving common pipeline.</param>
    /// <param name="commands">Layered commands borrowed during this call only.</param>
    /// <param name="target">This admission's native destination and geometry.</param>
    /// <param name="resources">Borrowed per-run drawing services.</param>
    /// <param name="effectShaders">Borrowed optional effect services.</param>
    /// <param name="imageInput">Optional exact native image/state projection.</param>
    /// <param name="cancellationToken">Cancellation during analysis and subsequent preparation.</param>
    public void AppendTo(GraphicsPipelineBuilder pipeline, RenderGraphDrawList2D commands, DrawingTarget2D target, DrawingPipelineResources2D resources, ImageEffectShaders? effectShaders = null, Func<IGraphicsTextureView, DrawingTextureInput2D>? imageInput = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(commands);
        Append(pipeline, commands.Commands, commands, target, resources, effectShaders, imageInput, cancellationToken);
    }

    /// <summary>Declares a fresh recording from the borrowed input.</summary>
    /// <param name="pipeline">The borrowed receiving builder.</param>
    /// <param name="input">The current borrowed recording.</param>
    /// <param name="cancellationToken">Cancels declaration and preparation.</param>
    public void AppendTo(GraphicsPipelineBuilder pipeline, DrawingRecording2D input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        Append(pipeline, input.Commands, input.Layers, input.Target, input.Resources, input.EffectShaders, input.ImageInput, cancellationToken);
    }

    /// <summary>Closes admission, retires participating recordings, and releases isolated retained storage. Failed disposal is retryable.</summary>
    /// <remarks>Finish all GPU and command use of shared recordings before disposal. Shared plan retirement occurs once; another renderer's retained assets and independent recordings remain live.</remarks>
    public void Dispose() => _scope.Dispose();

    internal void ValidateAdmission(GraphicsPipelineBuilder pipeline) => _scope.ValidateBinding(pipeline);

    internal T InScope<T>(GraphicsPipelineBuilder pipeline, Func<T> append)
    {
        _scope.Bind(pipeline);
        GraphicsPipelineSessionScope? previousScope = pipeline.SessionScope;
        GraphicsSessionAssets? previousAssets = pipeline.SessionAssets;
        ArgumentTableSessionCache? previousTables = pipeline.SessionTables;
        GraphicsRendererStorage? previousData = pipeline.RendererStorage;
        if (pipeline.SessionOwned)
        {
            pipeline.SessionScope = _scope;
            pipeline.SessionAssets = null;
            pipeline.SessionTables = null;
            pipeline.RendererStorage = ReferenceEquals(previousScope, _scope) ? previousData : _data.NextInvocation();
        }

        try
        {
            return append();
        }
        finally
        {
            pipeline.SessionScope = previousScope;
            pipeline.SessionAssets = previousAssets;
            pipeline.SessionTables = previousTables;
            pipeline.RendererStorage = previousData;
        }
    }

    private void Append(GraphicsPipelineBuilder pipeline, DrawList2D commands, RenderGraphDrawList2D? layers, DrawingTarget2D target, DrawingPipelineResources2D resources, ImageEffectShaders? shaders, Func<IGraphicsTextureView, DrawingTextureInput2D>? imageInput, CancellationToken token)
        => InScope(pipeline, () =>
        {
            AppendCore(pipeline, commands, layers, target, resources, shaders, imageInput, token);
            return true;
        });

    private void AppendCore(GraphicsPipelineBuilder pipeline, DrawList2D commands, RenderGraphDrawList2D? layers, DrawingTarget2D target, DrawingPipelineResources2D resources, ImageEffectShaders? shaders, Func<IGraphicsTextureView, DrawingTextureInput2D>? imageInput, CancellationToken token)
        => _policy.AppendImmediate(pipeline, commands, layers, target, resources, shaders, imageInput, _capabilities, token);
}
