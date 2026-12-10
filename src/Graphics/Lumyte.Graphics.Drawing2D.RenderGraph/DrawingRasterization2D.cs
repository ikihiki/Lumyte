namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Selects interchangeable raster components under the same scene and session contract.</summary>
public enum DrawingRasterization2D
{
    /// <summary>Uses the standard analytic drawing records.</summary>
    Standard,

    /// <summary>Uses GPU scanline fills and GPU patch strokes, with standard components for other commands.</summary>
    GpuScanline,
}
