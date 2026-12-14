namespace Lumyte.Graphics.Drawing2D;

/// <summary>Selects the explicit quality policy for content that is not ready.</summary>
public enum DrawingFallbackPolicy2D
{
    /// <summary>Omits unavailable content; ready content is evaluated at the current transform.</summary>
    OmitUnready,

    /// <summary>Allows a previous compatible asset; renderers may use an exact current-coordinate fallback.</summary>
    ReprojectPrevious,
}
