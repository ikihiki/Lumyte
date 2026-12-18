using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>Owns an unpublished image reservation until publication or cancellation.</summary>
public sealed class DrawingImageReservation2D : IDisposable
{
    private DrawingImageBudget2D? _budget;

    internal DrawingImageReservation2D(DrawingImageBudget2D budget, long bytes)
    {
        _budget = budget;
        Bytes = bytes;
    }

    /// <summary>Gets the reserved charge.</summary>
    public long Bytes { get; }

    /// <summary>Transfers a completed, sampleable image and its charge into shared frame-safe ownership.</summary>
    /// <param name="image">The exclusively owned image after its writes have completed.</param>
    /// <returns>The cache owner's image reference.</returns>
    public DrawingVirtualImage2D Publish(IGraphicsTexture image)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (image.MipLevels != 1 || image.ArrayLayers != 1 || (image.Usage & TextureUsage.Sampled) == 0
            || DrawingImageBudget2D.EstimateBytes(image.Width, image.Height, image.Format) > Bytes)
        {
            throw new ArgumentException("Published images must be sampleable single-level color images within their reservation.", nameof(image));
        }

        DrawingImageBudget2D budget = Interlocked.Exchange(ref _budget, null) ?? throw new ObjectDisposedException(nameof(DrawingImageReservation2D));
        return new(image, budget, Bytes);
    }

    /// <summary>Returns an unpublished reservation once. Drain any executing work before calling.</summary>
    public void Dispose() => Interlocked.Exchange(ref _budget, null)?.Return(Bytes);

    /// <summary>Transfers ownership to a new holder and makes the original holder inert.</summary>
    /// <returns>The new exclusive reservation owner.</returns>
    public DrawingImageReservation2D Move()
    {
        DrawingImageBudget2D budget = Volatile.Read(ref _budget) ?? throw new ObjectDisposedException(nameof(DrawingImageReservation2D));
        var moved = new DrawingImageReservation2D(budget, Bytes);
        if (!ReferenceEquals(Interlocked.CompareExchange(ref _budget, null, budget), budget))
        {
            throw new ObjectDisposedException(nameof(DrawingImageReservation2D));
        }

        return moved;
    }
}
