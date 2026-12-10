namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Reusable component definitions; every renderer owns its own preparation and native resources.</summary>
public static class DrawingPipelineComponents2D
{
    /// <summary>Gets the standard analytic preparation, transfer and drawing component.</summary>
    public static DrawingPipelineComponent2D Standard { get; } = new(DrawingPipelineBuilder2D.Standard);

    /// <summary>Gets scanline fills and GPU patch strokes, with ordered standard fallback for unsupported input.</summary>
    /// <remarks>Immediate native preparation requires session-owned execution. Layered input uses the standard layer components.</remarks>
    public static DrawingPipelineComponent2D GpuScanline { get; } = new(owner => new DrawingScanlineSceneState(owner));
}
