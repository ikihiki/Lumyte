namespace Lumyte.Graphics.Drawing2D;

/// <summary>Owns immutable frame placements and independent pins through completion of their image reads.</summary>
/// <remarks>Dispose after GPU completion or confirmed abandonment before submission, never merely after recording.</remarks>
public sealed class DrawingVirtualFrame2D : IDisposable
{
    private readonly List<IDisposable> _pins = [];
    private readonly DrawingImagePlacement2D[] _images;
    private bool _retiring;

    /// <summary>Initializes a new instance of the <see cref="DrawingVirtualFrame2D"/> class.</summary>
    /// <param name="missingCount">The number of visible requests not ready at capture.</param>
    /// <param name="placements">Serialized-owner cache entries in painter order; copied before returning.</param>
    public DrawingVirtualFrame2D(IReadOnlyList<DrawingVirtualImagePlacement2D> placements, int missingCount = 0)
    {
        ArgumentNullException.ThrowIfNull(placements);
        ArgumentOutOfRangeException.ThrowIfNegative(missingCount);
        MissingCount = missingCount;
        _images = new DrawingImagePlacement2D[placements.Count];
        try
        {
            for (int i = 0; i < placements.Count; i++)
            {
                DrawingVirtualImagePlacement2D placement = placements[i];
                ArgumentNullException.ThrowIfNull(placement.Image);
                _pins.Add(placement.Image.Pin());
                _images[i] = new(placement.Image.Image, placement.Destination, placement.Clip);
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>Gets visible requests omitted because content was not ready.</summary>
    public int MissingCount { get; }

    /// <summary>Gets the immutable placements while this frame remains active.</summary>
    public ReadOnlyMemory<DrawingImagePlacement2D> Images
    {
        get
        {
            ObjectDisposedException.ThrowIf(_retiring, this);
            return _images;
        }
    }

    /// <summary>Returns pins once. Failed resource disposal retains the remaining pins for a retry.</summary>
    public void Dispose()
    {
        _retiring = true;
        while (_pins.Count != 0)
        {
            _pins[^1].Dispose();
            _pins.RemoveAt(_pins.Count - 1);
        }
    }
}
