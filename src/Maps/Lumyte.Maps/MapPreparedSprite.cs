using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Maps;

/// <summary>Immutable raster sprite borrowing its image/view/sampler/allocation through every consuming GPU completion.</summary>
/// <remarks>Map/style/session disposal never releases borrowed graphics resources. The application retains their owner.</remarks>
public sealed class MapPreparedSprite
{
    /// <summary>Initializes a new instance of the <see cref="MapPreparedSprite"/> class outside recording.</summary>
    /// <param name="image">Borrowed sampled color atlas.</param>
    /// <param name="entry">Validated metadata for a non-SDF sprite inside the atlas view.</param>
    public MapPreparedSprite(Image2D image, MapLibreSpriteEntry entry)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.IsSdf)
        {
            throw new NotSupportedException("Single-channel SDF sprites require a separate renderer.");
        }

        if (!float.IsFinite(entry.LogicalWidth) || !float.IsFinite(entry.LogicalHeight)
            || entry.LogicalWidth <= 0 || entry.LogicalHeight <= 0 || entry.LogicalWidth > 16384 || entry.LogicalHeight > 16384)
        {
            throw new ArgumentException("Raster sprite logical dimensions exceed capacity.");
        }

        // Validate image source and view before a session can begin writing commands.
        _ = PaintGraph2D.ImagePattern(new() { View = image.View, Source = entry.Region, Alpha = image.Alpha });
        Image = image;
        Entry = entry;
    }

    /// <summary>Gets the borrowed atlas image, retained externally through final GPU completion.</summary>
    public Image2D Image { get; }

    /// <summary>Gets immutable atlas metadata.</summary>
    public MapLibreSpriteEntry Entry { get; }
}
