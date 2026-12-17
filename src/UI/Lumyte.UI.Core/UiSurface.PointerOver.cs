using System.Numerics;

namespace Lumyte.UI;

/// <summary>Tracks hover independently of pointer activation and capture.</summary>
public sealed partial class UiSurface
{
    private readonly HashSet<UiElement> _pointerOver = new(ReferenceEqualityComparer.Instance);
    private Vector2? _hoverPosition;

    internal void RemovePointerOver(UiElement element)
    {
        if (_pointerOver.Remove(element))
        {
            element.SetPointerOver(false);
        }
    }

    private UiElement? UpdatePointerOver(Vector2? position)
    {
        _hoverPosition = position;
        var next = new HashSet<UiElement>(ReferenceEqualityComparer.Instance);
        UiElement? hit = position is { } point && UiInputGeometry.Contains(Vector2.Zero, _viewport, point)
            ? _rootElement.FindInputHit(point, _inputVersion) : null;
        for (UiElement? current = hit; current is not null; current = current.Parent)
        {
            next.Add(current);
        }

        List<Exception>? failures = null;
        foreach (UiElement previous in _pointerOver.ToArray())
        {
            if (!next.Contains(previous))
            {
                try
                {
                    RemovePointerOver(previous);
                }
                catch (Exception error)
                {
                    (failures ??= []).Add(error);
                }
            }
        }

        foreach (UiElement current in next)
        {
            if (!_isDisposed && ReferenceEquals(current.Surface, this) && _pointerOver.Add(current))
            {
                try
                {
                    current.SetPointerOver(true);
                }
                catch (Exception error)
                {
                    (failures ??= []).Add(error);
                }
            }
        }

        ThrowFailures(failures);
        return hit;
    }
}
