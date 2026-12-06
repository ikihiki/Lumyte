namespace Lumyte.Graphics.Drawing2D;

/// <summary>Optional genuine offscreen group-opacity capability, without a dependency on a particular graph backend.</summary>
public interface IOpacityLayerCanvas2D
{
    /// <summary>Begins a finite isolated group; opacity is applied once to its completed content, never per primitive.</summary>
    /// <param name="bounds">Logical content bounds in the current transform.</param>
    /// <param name="opacity">Finite group opacity in [0,1].</param>
    void BeginOpacityLayer(Rect2D bounds, float opacity);

    /// <summary>Ends the current isolated opacity group, restoring its entry transform and clip.</summary>
    void EndOpacityLayer();
}
