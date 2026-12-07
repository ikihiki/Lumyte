using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.UI.Application;

/// <summary>Internal sample-only drawing override; the default presenter uses Renderer2D.</summary>
internal interface IUiDrawingPreview : IDisposable
{
    /// <summary>Completes drawing into the borrowed intermediate before window acquisition.</summary>
    /// <param name="scene">The borrowed immutable scene.</param>
    /// <param name="target">The borrowed intermediate target.</param>
    /// <param name="attachmentBarrier">The transition from the target's current state to ColorAttachment.</param>
    /// <returns>Completion after GPU drawing and temporary resource retirement.</returns>
    Task DrawAsync(DrawingSnapshot2D scene, RenderTarget2D target, TextureBarrierDesc attachmentBarrier);
}
