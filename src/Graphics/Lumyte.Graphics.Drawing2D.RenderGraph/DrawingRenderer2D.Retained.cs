using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Retains scene-node pages using explicit revisions and completed-record acknowledgments.</summary>
public sealed partial class DrawingRenderer2D
{
    /// <summary>Declares a guarded scene using stable node pages. Keep the lease alive through asynchronous recording preparation.</summary>
    /// <param name="pipeline">The bound session's retained receiving graph.</param>
    /// <param name="scene">The guarded scene revision.</param>
    /// <param name="target">The current external or linked destination.</param>
    /// <param name="resources">Borrowed drawing services.</param>
    /// <param name="cancellationToken">Cancels declaration and preparation.</param>
    public void AppendTo(GraphicsPipelineBuilder pipeline, DrawingSceneReadLease2D scene, DrawingTarget2D target, DrawingPipelineResources2D resources, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(resources);
        ValidateRetainedAdmission(pipeline, scene);
        DrawingRecordCompiler2D.ValidateTarget(target);
        resources.ValidateDevice(pipeline.Device!);
        cancellationToken.ThrowIfCancellationRequested();
        if (target.Image.Linked is { } linked)
        {
            pipeline.CheckResource(linked);
        }

        InScope(pipeline, () =>
        {
            GraphicsRendererStorage data = pipeline.RendererStorage!;
            if (data.RetainedState is not DrawingRetainedSceneState state)
            {
                state = new(data);
                data.RetainedState = state;
            }

            state.Append(pipeline, scene, target, resources, _capabilities, cancellationToken);
            return true;
        });
    }

    /// <summary>Acknowledges successful GPU completion before command disposal, enabling unchanged scene pages to skip uploads.</summary>
    /// <param name="commands">The same successfully recorded command buffer, still in Completed state.</param>
    public void CompleteRetained(IGraphicsCommandBuffer commands)
    {
        ArgumentNullException.ThrowIfNull(commands);
        _scope.ValidateRetainedCompletion();
        if (commands.State != CommandBufferState.Completed)
        {
            throw new InvalidOperationException("Retained content requires completed, undisposed commands; discarded or failed recordings cannot become clean.");
        }

        bool acknowledged = false;
        _data.VisitRetained(owner =>
        {
            if (owner is IGraphicsRendererRetainedState retained)
            {
                acknowledged |= retained.Complete(commands);
            }
        });
        if (!acknowledged)
        {
            throw new InvalidOperationException("Commands are not the pending retained recording of this renderer.");
        }
    }

    internal void ValidateRetainedAdmission(GraphicsPipelineBuilder pipeline, DrawingSceneReadLease2D scene)
    {
        ValidateAdmission(pipeline);
        if (!pipeline.SessionOwned || _rules.Length != 0 || _commandRules.Length != 0)
        {
            throw new NotSupportedException("Retained scenes require the bound session recording path and standard drawing components.");
        }

        _ = scene.Revision;
    }
}
