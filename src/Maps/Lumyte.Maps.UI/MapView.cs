using Lumyte.UI;

namespace Lumyte.Maps.UI;

/// <summary>A declaration borrowing an explicitly owned map session for UI input and recording.</summary>
public sealed class MapView : Compose.Definitions.Widget
{
    /// <summary>Gets or initializes the borrowed session. A mounted element cannot replace it.</summary>
    public required MapSession Session { get; init; }

    /// <summary>Gets a value indicating whether the UI canvas records the map; disable when an external scene renderer owns its drawing.</summary>
    public bool RecordDrawing { get; init; } = true;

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
        base.ValidateDeclaration(context);
    }
}
