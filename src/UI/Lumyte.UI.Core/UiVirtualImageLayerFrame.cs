using System.Numerics;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.UI;

/// <summary>Connects a pinned Drawing2D virtual frame to ordinary UI image-layer presentation.</summary>
public sealed class UiVirtualImageLayerFrame : UiImageLayerFrame
{
    private readonly DrawingImagePlacement2D[] _images;
    private DrawingVirtualFrame2D? _frame;

    /// <summary>Initializes a new instance of the <see cref="UiVirtualImageLayerFrame"/> class.</summary>
    /// <param name="frame">The frame whose ownership transfers on successful construction.</param>
    public UiVirtualImageLayerFrame(DrawingVirtualFrame2D frame)
        : this(frame, Matrix3x2.Identity)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="UiVirtualImageLayerFrame"/> class with snapshot placement.</summary>
    /// <param name="frame">The frame whose ownership transfers on successful construction.</param>
    /// <param name="placement">Positive axis scales and translation from the same UI scene snapshot.</param>
    public UiVirtualImageLayerFrame(DrawingVirtualFrame2D frame, Matrix3x2 placement)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (!(placement.M11 > 0 && placement.M22 > 0) || placement.M12 != 0 || placement.M21 != 0
            || !float.IsFinite(placement.M11) || !float.IsFinite(placement.M22) || !float.IsFinite(placement.M31) || !float.IsFinite(placement.M32))
        {
            throw new ArgumentException("Image layers require positive axis scales and finite translations.", nameof(placement));
        }

        _images = frame.Images.ToArray();
        for (int i = 0; i < _images.Length; i++)
        {
            DrawingImagePlacement2D image = _images[i];
            Rect2D destination = Transform(image.Destination);
            Rect2D clip = Transform(image.Clip);
            if (!float.IsFinite(destination.X + destination.Width) || !float.IsFinite(destination.Y + destination.Height)
                || !float.IsFinite(clip.X + clip.Width) || !float.IsFinite(clip.Y + clip.Height))
            {
                throw new ArgumentOutOfRangeException(nameof(placement), "Image placements must remain finite after transformation.");
            }

            _images[i] = image with { Destination = destination, Clip = clip };
        }

        _frame = frame;

        Rect2D Transform(Rect2D rect) => new((rect.X * placement.M11) + placement.M31, (rect.Y * placement.M22) + placement.M32, rect.Width * placement.M11, rect.Height * placement.M22);
    }

    /// <inheritdoc/>
    public override ReadOnlyMemory<DrawingImagePlacement2D> Images
    {
        get
        {
            _ = (_frame ?? throw new ObjectDisposedException(nameof(UiVirtualImageLayerFrame))).Images;
            return _images;
        }
    }

    /// <summary>Gets the visible requests not yet represented by completed images.</summary>
    public int MissingCount => (_frame ?? throw new ObjectDisposedException(nameof(UiVirtualImageLayerFrame))).MissingCount;

    /// <inheritdoc/>
    public override void Dispose()
    {
        _frame?.Dispose();
        _frame = null;
    }
}
