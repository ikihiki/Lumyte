namespace Lumyte.Graphics.Drawing2D;

/// <summary>Optional isolated group compositing against a stable backdrop, not per-primitive blending.</summary>
public interface IBlendLayerCanvas2D : IOpacityLayerCanvas2D
{
    /// <summary>Begins an isolated layer whose completed premultiplied-linear surface blends with its captured backdrop.</summary>
    /// <param name="bounds">Finite logical content bounds.</param>
    /// <param name="opacity">Finite group opacity in [0,1], applied before blending.</param>
    /// <param name="mode">Defined premultiplied composite operation.</param>
    void BeginBlendLayer(Rect2D bounds, float opacity, CompositeMode2D mode);
}
