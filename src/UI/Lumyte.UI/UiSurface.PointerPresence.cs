using System.Numerics;

namespace Lumyte.UI;

/// <summary>Maintains noncapturing mouse presence independently of ordinary bubbling.</summary>
public sealed partial class UiSurface
{
    private readonly Dictionary<long, (Vector2 Position, UiElement[] Path)> _pointerPresence = [];

    private static void NotifyPresence(UiElement node, long pointerId, bool inside, Vector2 position, ref List<Exception>? failures)
    {
        try
        {
            node.InvokePointerPresence(new(pointerId, inside, position - node.InputOrigin));
        }
        catch (Exception failure)
        {
            (failures ??= []).Add(failure);
        }
    }

    private void UpdatePointerPresence(UiPointerInput pointer)
    {
        if (!_rootElement.HasPointerPresenceObservers)
        {
            if (_pointerPresence.ContainsKey(pointer.PointerId))
            {
                ClearPointerPresence(pointer.PointerId);
            }

            return;
        }

        if (pointer.Device != UiPointerDevice.Mouse || pointer.Phase == UiPointerPhase.Cancel || _pointerCaptures.ContainsKey(pointer.PointerId))
        {
            ClearPointerPresence(pointer.PointerId);
            return;
        }

        if (pointer.Phase is not (UiPointerPhase.Move or UiPointerPhase.Down))
        {
            return;
        }

        var next = new List<UiElement>();
        UiElement? hit = UiInputGeometry.Contains(Vector2.Zero, _viewport, pointer.Position)
            ? _rootElement.FindInputHit(pointer.Position, _inputVersion) : null;
        for (UiElement? node = hit; node is not null; node = node.Parent)
        {
            if (node.ReceivesPointerPresence)
            {
                next.Add(node);
            }
        }

        _pointerPresence.Remove(pointer.PointerId, out (Vector2 Position, UiElement[] Path) previous);
        UiElement[] path = next.ToArray();
        if (path.Length > 0)
        {
            _pointerPresence[pointer.PointerId] = (pointer.Position, path);
        }

        List<Exception>? failures = null;
        foreach (UiElement node in previous.Path ?? [])
        {
            if (!next.Contains(node) && ReferenceEquals(node.Surface, this))
            {
                NotifyPresence(node, pointer.PointerId, false, pointer.Position, ref failures);
            }
        }

        foreach (UiElement node in path)
        {
            if (!_pointerPresence.TryGetValue(pointer.PointerId, out (Vector2 Position, UiElement[] Path) current) || !ReferenceEquals(current.Path, path))
            {
                break;
            }

            if (!_isDisposed && ReferenceEquals(node.Surface, this) && ReferenceEquals(node.InputVersion, _inputVersion) && UiInputGeometry.AcceptsInput(node))
            {
                NotifyPresence(node, pointer.PointerId, true, pointer.Position, ref failures);
            }
        }

        ThrowInputFailures(failures);
    }

    private void RefreshPointerPresence(ref List<Exception>? failures)
    {
        foreach ((long id, (Vector2 Position, UiElement[] Path) presence) in _pointerPresence.ToArray())
        {
            if (_isDisposed || !_pointerPresence.TryGetValue(id, out (Vector2 Position, UiElement[] Path) current) || !ReferenceEquals(current.Path, presence.Path))
            {
                continue;
            }

            try
            {
                UpdatePointerPresence(new(id, UiPointerPhase.Move, presence.Position));
            }
            catch (Exception failure)
            {
                (failures ??= []).Add(failure);
            }
        }
    }

    private void CancelPointerPresence(IReadOnlySet<UiElement> cancelled, ref List<Exception>? failures)
    {
        foreach ((long id, (Vector2 Position, UiElement[] Path) presence) in _pointerPresence.ToArray())
        {
            if (!presence.Path.Any(node => cancelled.Contains(node) || !AcceptsCurrentInput(node)))
            {
                continue;
            }

            try
            {
                ClearPointerPresence(id);
            }
            catch (Exception failure)
            {
                (failures ??= []).Add(failure);
            }
        }
    }

    private void ClearPointerPresence(long? pointerId = null)
    {
        List<Exception>? failures = null;
        foreach (long id in pointerId is { } one ? new[] { one } : _pointerPresence.Keys.ToArray())
        {
            if (!_pointerPresence.Remove(id, out (Vector2 Position, UiElement[] Path) previous))
            {
                continue;
            }

            foreach (UiElement node in previous.Path)
            {
                if (ReferenceEquals(node.Surface, this))
                {
                    NotifyPresence(node, id, false, previous.Position, ref failures);
                }
            }
        }

        ThrowInputFailures(failures);
    }
}
