namespace Lumyte.Graphics.Drawing2D;

/// <summary>Chooses the built-in stroke path. Unsupported inputs use the standard draw records.</summary>
public enum DrawingPathStrokeMode2D
{
    /// <summary>Uses GPU patches for sufficiently complex runs of compatible strokes.</summary>
    Auto,

    /// <summary>Always prepares ordinary draw records.</summary>
    Records,

    /// <summary>Prefers GPU patches even for short runs of compatible strokes.</summary>
    GpuPatches,
}
