namespace Lumyte.Graphics.Drawing2D;

/// <summary>Describes reusable local analysis, independently of a viewport or device.</summary>
public sealed record DrawingPreparationProfile2D
{
    /// <summary>Gets the expected maximum physical pixels per local unit; execution rechecks precision.</summary>
    public float MaximumPhysicalScale { get; init; } = 4;

    /// <summary>Gets the maximum physical approximation error.</summary>
    public float MaximumErrorPixels { get; init; } = .25f;

    /// <summary>Gets an optional local indexing cell size, without changing geometry or compositing.</summary>
    public float? PreferredLocalTileSize { get; init; }

    internal void Validate()
    {
        if (!float.IsFinite(MaximumPhysicalScale) || MaximumPhysicalScale <= 0 || MaximumPhysicalScale > float.MaxValue / 128)
        {
            throw new ArgumentOutOfRangeException(nameof(MaximumPhysicalScale));
        }

        if (!float.IsFinite(MaximumErrorPixels) || MaximumErrorPixels <= 0 || MaximumPhysicalScale * Math.Max(1, .25 / MaximumErrorPixels) > float.MaxValue / 128)
        {
            throw new ArgumentOutOfRangeException(nameof(MaximumErrorPixels));
        }

        if (PreferredLocalTileSize is { } size && (!float.IsFinite(size) || size <= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(PreferredLocalTileSize));
        }
    }
}
