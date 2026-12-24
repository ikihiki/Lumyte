using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.UI;
using Lumyte.UI.Collections;
using Lumyte.UI.Controls;
using Widget = Lumyte.UI.Widget;

namespace Lumyte.Documentation.Examples;

/// <summary>Displays one borrowed menu or collection popup on a preview canvas.</summary>
public sealed class PreviewPopupHost : IMenuPopupHost, ICollectionPopupHost, IDisposable
{
    private readonly Lumyte.UI.Styling.UiTheme? _theme = UiPreview.BuildingTheme;
    private Request? _current;
    private UiSurface? _surface;
    private Vector2 _offset;

    internal bool HasActiveInput => _current is { Passive: false, Closing: false };

    /// <inheritdoc/>
    public IDisposable Open(UiElement anchor, Vector2 size, Func<Widget> createContent, Action closed) =>
        Open(anchor, size, createContent, false, closed);

    /// <inheritdoc/>
    public IDisposable Open(UiElement anchor, Vector2 size, Func<Widget> createContent, bool passive, Action closed)
    {
        Close();
        _current = new Request(anchor, size, createContent, passive, closed);
        return _current;
    }

    /// <inheritdoc/>
    public void ItemInvoked(UiElement anchor) => _current?.Dispose();

    /// <inheritdoc/>
    public void Dispose() => Close();

    internal void Record(Canvas2D canvas)
    {
        if (_current is not { } request)
        {
            return;
        }

        if (request.Closing || !request.Anchor.IsMounted)
        {
            Close();
            return;
        }

        if (_surface is null)
        {
            Widget content = request.CreateContent();
            _surface = new UiSurface(_theme is null ? content : Lumyte.UI.Compose.Theme(_theme)[content]);
            _surface.SetViewport(request.Size);
        }

        _surface.UpdateTree();
        _surface.UpdateLayout();

        // Alignment and padding are modifiers. Bounds alone can span the entire viewport.
        var origin = new Vector2(0, request.Anchor.ContentSize.Y);
        for (UiElement? element = request.Anchor; element is not null; element = element.Parent)
        {
            origin += new Vector2(element.Bounds.X + element.ContentBounds.X, element.Bounds.Y + element.ContentBounds.Y);
        }

        _offset = Vector2.Clamp(origin, Vector2.Zero, Vector2.Max(Vector2.Zero, new Vector2(320, 180) - request.Size));
        canvas.Save();
        try
        {
            canvas.Translate(_offset);
            _surface.Record(canvas);
        }
        finally
        {
            canvas.Restore();
        }
    }

    internal bool Click(Vector2 point)
    {
        if (_current is not { Passive: false } request || _surface is null)
        {
            return false;
        }

        Vector2 local = point - _offset;
        if (local.X < 0 || local.Y < 0 || local.X >= request.Size.X || local.Y >= request.Size.Y)
        {
            Close();
            return true;
        }

        // A selection can dispose its token during dispatch. Drain it after input returns.
        _surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, local));
        _surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Up, local));
        if (request.Closing)
        {
            Close();
        }

        return true;
    }

    private void Close()
    {
        Request? request = _current;
        _current = null;
        _surface?.Dispose();
        _surface = null;
        request?.Closed();
    }

    private sealed record Request(UiElement Anchor, Vector2 Size, Func<Widget> CreateContent, bool Passive, Action Closed) : IDisposable
    {
        internal bool Closing { get; private set; }

        public void Dispose() => Closing = true;
    }
}
