namespace Lumyte.Maps.UI;

/// <summary>Chooses who records a map element's content.</summary>
public enum MapRenderingMode
{
    /// <summary>Record the map directly on the ordinary UI canvas.</summary>
    Canvas,

    /// <summary>Prepare complete tiles on workers and composite them at this element's position.</summary>
    Tiled,

    /// <summary>Only manage input and layout for an external drawing owner.</summary>
    External,
}
