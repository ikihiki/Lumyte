using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Input.Abstractions;

namespace Lumyte.UI.Charts;

internal sealed class ChartInspector
{
    private readonly ChartInspectionState _state = new();
    private ChartInspection? _options;
    private long? _pointer;
    private ChartViewport? _viewport;
    private ChartSeries[] _series = [];
    private Rect2D _plot;

    internal Rect2D Plot => _plot;

    internal ChartSelection? Selection => _state.Selection;

    internal Widget Wrap(Widget body, ChartInspection? options) => options is null ? body
        : new ChartInspectionFrame(body, new ChartInspectionOverlay(_state));

    internal void Configure(ChartInspection? options, ChartViewport viewport, IReadOnlyList<ChartSeries> series)
    {
        bool changed = !ReferenceEquals(options, _options) || viewport != _viewport || !_series.SequenceEqual(series);
        _options = options;
        _viewport = viewport;
        _series = series.ToArray();
        if (changed)
        {
            Clear();
        }
    }

    internal void Layout(UiElement root)
    {
        Rect2D? plot = FindPlot(root, Vector2.Zero, isRoot: true);
        Rect2D next = plot ?? default;
        if (_plot != next)
        {
            _plot = next;
            Clear();
        }
    }

    internal void Presence(UiPointerPresenceState state)
    {
        if (_options is null)
        {
            return;
        }

        if (!state.IsInside || !Contains(state.Position))
        {
            if (_pointer == state.PointerId)
            {
                Clear();
            }

            return;
        }

        _pointer = state.PointerId;
        Hit? closest = null;
        double distance = (double)_options.HitRadius * _options.HitRadius;
        double span = _viewport!.MaximumX - _viewport.MinimumX;
        double left = _viewport.MinimumX + (((double)state.Position.X - _plot.X - _options.HitRadius) / _plot.Width * span);
        double right = _viewport.MinimumX + (((double)state.Position.X - _plot.X + _options.HitRadius) / _plot.Width * span);
        foreach (Hit hit in Hits(left, right))
        {
            double dx = hit.Position.X - state.Position.X, dy = hit.Position.Y - state.Position.Y;
            double squared = (dx * dx) + (dy * dy);
            if (squared <= distance)
            {
                closest = hit;
                distance = squared;
            }
        }

        Select(closest);
    }

    internal UiInputResult Input(in UiInputContext context)
    {
        if (_options is null)
        {
            return UiInputResult.Unhandled;
        }

        if (context.Input is UiFocusChangedInput { IsFocused: false } or UiFocusLostInput or UiPointerInput { Phase: UiPointerPhase.Cancel })
        {
            Clear();
            return UiInputResult.Unhandled;
        }

        if (context.Input is UiPointerInput { Phase: UiPointerPhase.Down } pointer && context.PointerPosition is { } position && Contains(position))
        {
            context.RequestFocus();
            Presence(new(pointer.PointerId, true, position));
            return UiInputResult.Handled;
        }

        if (context.Input is not UiKeyInput { IsDown: true } key || !context.IsFocused || key.Modifiers != UiModifiers.None)
        {
            return UiInputResult.Unhandled;
        }

        if (key.Key == Key.Escape)
        {
            Clear();
            return UiInputResult.Handled;
        }

        if (key.Key is not (Key.ArrowLeft or Key.ArrowRight or Key.ArrowUp or Key.ArrowDown or Key.Home or Key.End))
        {
            return UiInputResult.Unhandled;
        }

        Hit[] hits = Hits().ToArray();
        if (hits.Length == 0)
        {
            Clear();
            return UiInputResult.Handled;
        }

        int current = Array.FindIndex(hits, hit => hit.Selection == Selection);
        int index = key.Key switch
        {
            Key.Home => 0,
            Key.End => hits.Length - 1,
            Key.ArrowLeft or Key.ArrowUp => current < 0 ? hits.Length - 1 : Math.Max(0, current - 1),
            _ => current < 0 ? 0 : Math.Min(hits.Length - 1, current + 1),
        };
        Select(hits[index]);
        return UiInputResult.Handled;
    }

    internal void Clear()
    {
        _pointer = null;
        _state.Update(null, _plot, Vector2.Zero, _options);
    }

    private static Rect2D? FindPlot(UiElement element, Vector2 origin, bool isRoot = false)
    {
        if (!isRoot)
        {
            origin += new Vector2(element.Bounds.X + element.ContentBounds.X, element.Bounds.Y + element.ContentBounds.Y);
        }

        if (element is LinePlotElement or ScatterPlotElement)
        {
            return new(origin.X, origin.Y, element.ContentSize.X, element.ContentSize.Y);
        }

        foreach (UiElement child in element.Children)
        {
            if (FindPlot(child, origin) is { } result)
            {
                return result;
            }
        }

        return null;
    }

    private bool Contains(Vector2 point) => _plot.Width > 0 && _plot.Height > 0
        && point.X >= _plot.X && point.X <= _plot.X + _plot.Width && point.Y >= _plot.Y && point.Y <= _plot.Y + _plot.Height;

    private IEnumerable<Hit> Hits(double? minimumX = null, double? maximumX = null)
    {
        if (_viewport is not { } bounds || _plot.Width <= 0 || _plot.Height <= 0)
        {
            yield break;
        }

        foreach (ChartSeries series in _series)
        {
            int start = series.Index?.Bound(Math.Max(bounds.MinimumX, minimumX ?? bounds.MinimumX)) ?? 0;
            int end = series.Index?.Bound(Math.Min(bounds.MaximumX, maximumX ?? bounds.MaximumX), upper: true) ?? series.Points.Count;
            for (int i = start; i < end; i++)
            {
                ChartPoint point = series.Points[i];
                if (point.Y is not { } y || point.X < bounds.MinimumX || point.X > bounds.MaximumX || y < bounds.MinimumY || y > bounds.MaximumY)
                {
                    continue;
                }

                double x = (point.X - bounds.MinimumX) / (bounds.MaximumX - bounds.MinimumX);
                double ny = (y - bounds.MinimumY) / (bounds.MaximumY - bounds.MinimumY);
                Vector2 position = new(_plot.X + ((float)x * _plot.Width), _plot.Y + ((float)(1 - ny) * _plot.Height));
                yield return new(new(series.Key, series.Name, i, point.X, y), position);
            }
        }
    }

    private void Select(Hit? hit) => _state.Update(hit?.Selection, _plot, hit?.Position ?? Vector2.Zero, _options);

    private sealed record Hit(ChartSelection Selection, Vector2 Position);
}
