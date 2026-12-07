namespace Lumyte.Graphics.Drawing2D;

/// <summary>Selects whether preparation may publish an incomplete scene.</summary>
public enum DrawingFrameAvailability2D
{
    /// <summary>Prepares all required content before returning.</summary>
    Complete,

    /// <summary>Publishes ready content in painter order and reports missing work.</summary>
    Progressive,
}
