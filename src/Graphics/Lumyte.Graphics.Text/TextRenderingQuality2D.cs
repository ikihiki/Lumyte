namespace Lumyte.Graphics.Text;

/// <summary>Selects the rendering policy for prepared text.</summary>
public enum TextRenderingQuality2D
{
    /// <summary>Uses coverage for small physical glyphs and MTSDF for larger glyphs.</summary>
    Auto,

    /// <summary>Prefers pre-rasterized coverage masks on a shared atlas.</summary>
    Fast,

    /// <summary>Prefers scalable MTSDF rendering.</summary>
    High,
}
