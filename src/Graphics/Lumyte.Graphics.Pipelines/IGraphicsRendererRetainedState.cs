using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Observes successful recording and explicit completed-command acknowledgment without submitting.</summary>
internal interface IGraphicsRendererRetainedState : IDisposable
{
    /// <summary>Predicts the successful candidate associated with these commands.</summary>
    /// <param name="commands">The successfully recorded commands.</param>
    void Recorded(IGraphicsCommandBuffer commands);

    /// <summary>Commits only the corresponding completed candidate.</summary>
    /// <param name="commands">The completed commands.</param>
    /// <returns>Whether this owner acknowledged the commands.</returns>
    bool Complete(IGraphicsCommandBuffer commands);
}
