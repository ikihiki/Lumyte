using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.UI;

/// <summary>Opt-in image composition at an element's own position in a retained UI scene.</summary>
public interface IUiImageLayerSource
{
    /// <summary>Gets the identity shared by successive declarations, or null for ordinary canvas recording.</summary>
    object? ImageLayerKey { get; }

    /// <summary>Creates the image producer for a single device and window on the UI owner.</summary>
    /// <param name="device">Borrowed until the producer is disposed.</param>
    /// <returns>A window-owned producer.</returns>
    IUiImageLayer CreateImageLayer(IGraphicDevice device);
}

/// <summary>Produces device-pixel images. The window disposes inactive producers after draining GPU reads.</summary>
public interface IUiImageLayer : IDisposable
{
    /// <summary>Captures placements on the UI owner during frame recording.</summary>
    /// <param name="placement">Translation and positive axis scales from the same scene snapshot.</param>
    /// <returns>An independently borrowed frame or null when inactive.</returns>
    UiImageLayerFrame? Acquire(Matrix3x2 placement);

    /// <summary>Allows paced work after foreground submission, independently of GPU completion.</summary>
    void OnSubmitted()
    {
    }
}

/// <summary>Borrowed image placements for one presentation. The host applies the element's inherited clip.</summary>
public abstract class UiImageLayerFrame : IDisposable
{
    /// <summary>Gets sampleable premultiplied images, valid through completion or abandonment.</summary>
    public abstract ReadOnlyMemory<DrawingImagePlacement2D> Images { get; }

    /// <summary>Ends a read after the GPU and all previous bindings are finished.</summary>
    /// <param name="timing">Measurement of the host's layered drawing.</param>
    public virtual void Complete(UiImageLayerTiming timing) => Dispose();

    /// <summary>Releases a read after abandonment or completion. Must be idempotent.</summary>
    public abstract void Dispose();
}
