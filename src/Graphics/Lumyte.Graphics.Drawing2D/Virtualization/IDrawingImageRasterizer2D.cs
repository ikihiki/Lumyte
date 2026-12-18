using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>Produces complete images while owning reservations until native work is safely retired.</summary>
/// <remarks>Implementations transfer the reservation with Move before asynchronous work so disposing the original holder cannot release in-flight storage.</remarks>
public interface IDrawingImageRasterizer2D
{
    /// <summary>Consumes the reservation on invocation and transfers only a fully written sampleable image.</summary>
    /// <param name="scene">Immutable scene borrowed through completion.</param>
    /// <param name="width">Output width.</param>
    /// <param name="height">Output height.</param>
    /// <param name="format">Output format.</param>
    /// <param name="reservation">Exclusive image reservation, retained for uncertain submissions.</param>
    /// <param name="nextFrame">Asynchronous submission admission; cancellation must unblock it.</param>
    /// <param name="cancellationToken">Cancels unpublished work without releasing executing resources.</param>
    /// <returns>The completed image owner and rendered region count.</returns>
    Task<(DrawingVirtualImage2D Image, int Regions)> RenderOwnedAsync(DrawingScene2D scene, uint width, uint height, TextureFormat format, DrawingImageReservation2D reservation, Func<CancellationToken, Task> nextFrame, CancellationToken cancellationToken = default);
}
