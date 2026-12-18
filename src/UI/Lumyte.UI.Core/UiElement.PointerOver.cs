namespace Lumyte.UI;

/// <summary>Shares pointer-over geometry with component implementations.</summary>
public partial class UiElement
{
    /// <summary>Gets a value indicating whether the current hovering pointer hits this subtree.</summary>
    public bool IsPointerOver { get; private set; }

    internal void SetPointerOver(bool value)
    {
        if (IsPointerOver != value)
        {
            IsPointerOver = value;
            InvalidateDrawing();
            OnPointerOverChanged(value);
        }
    }

    /// <summary>Observes pointer-over changes from the surface's ordinary hit-test geometry.</summary>
    /// <param name="isOver">Whether the pointer currently hits this subtree.</param>
    protected virtual void OnPointerOverChanged(bool isOver)
    {
    }
}
