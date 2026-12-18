namespace Lumyte.Graphics.Drawing2D;

/// <summary>Chooses how the built-in renderer prepares filled paths. Unsupported inputs use analytic coverage.</summary>
public enum DrawingPathFillMode2D
{
    /// <summary>Uses GPU scanlines for complex solid fills and analytic coverage for small runs.</summary>
    Auto,

    /// <summary>Uses the analytic path evaluator for all fills.</summary>
    Analytic,

    /// <summary>Prefers GPU scanlines even for small compatible fills.</summary>
    GpuScanline,
}
