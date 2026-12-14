using Lumyte.UI;

namespace Lumyte.Maps.UI;

/// <summary>A declaration borrowing an explicitly owned map session for UI input and recording.</summary>
public sealed class MapView : Compose.Definitions.Widget
{
    /// <summary>Gets or initializes the borrowed session. A mounted element cannot replace it.</summary>
    public required MapSession Session { get; init; }

    /// <summary>Gets the rendering route. Select Tiled to use element-owned tile preparation and image composition.</summary>
    public MapRenderingMode Rendering { get; init; }

    /// <summary>Gets optional configuration for the tiled route, frozen when the layer is created.</summary>
    public MapTileLayerOptions? TileLayer { get; init; }

    /// <summary>Gets a value indicating whether the UI canvas records the map. For compatibility false selects external rendering.</summary>
    public bool RecordDrawing
    {
        get => Rendering == MapRenderingMode.Canvas;
        init => Rendering = value ? MapRenderingMode.Canvas : MapRenderingMode.External;
    }

    /// <inheritdoc/>
    protected override UiElement CreateElement()
    {
        ArgumentNullException.ThrowIfNull(Session);
        return new MapElement(this);
    }

    /// <inheritdoc/>
    protected override void ValidateDeclaration(UiWidgetValidationContext context)
    {
        ArgumentNullException.ThrowIfNull(Session);
        if (!Enum.IsDefined(Rendering) || (Rendering != MapRenderingMode.Tiled && TileLayer is not null))
        {
            throw new InvalidOperationException("Tile configuration requires MapRenderingMode.Tiled.");
        }

        base.ValidateDeclaration(context);
    }
}
