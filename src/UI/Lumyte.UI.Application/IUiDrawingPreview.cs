using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.UI.Application;

/// <summary>Ordered host drawing for image layers or a diagnostic renderer. Ordinary UI uses Renderer2D.</summary>
internal interface IUiDrawingPreview : IDisposable
{
    /// <summary>Prepares drawing into the borrowed intermediate before window acquisition.</summary>
    /// <param name="scene">The borrowed immutable scene.</param>
    /// <param name="target">The borrowed intermediate target.</param>
    /// <param name="attachmentBarrier">The transition from the target's current state to ColorAttachment.</param>
    /// <returns>Work to submit on the same queue as the composition pass, or null for completed drawing.
    /// The presenter may abandon unsubmitted work without invoking the delegate.</returns>
    ValueTask<UiPreviewSubmit?> PrepareAsync(DrawingSnapshot2D scene, RenderTarget2D target, TextureBarrierDesc attachmentBarrier);

    /// <summary>Signals that the current frame's presentation work has been sent to the device.</summary>
    void OnFrameSubmitted()
    {
    }
}
