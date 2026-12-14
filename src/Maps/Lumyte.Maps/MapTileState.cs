namespace Lumyte.Maps;

/// <summary>Progress of a requested map tile at the current display settings.</summary>
public enum MapTileState
{
    /// <summary>The source tile is waiting for admission, acquisition or decoding.</summary>
    Loading,

    /// <summary>Source data is available and the tile is preparing or waiting for drawing work.</summary>
    Preparing,

    /// <summary>The tile renderer is producing an image, including any wait for submission.</summary>
    Rendering,

    /// <summary>The entire image is available for presentation.</summary>
    Ready,

    /// <summary>Source acquisition, command preparation or rendering failed.</summary>
    Failed,

    /// <summary>The cache could not admit this tile.</summary>
    BudgetLimited,
}
