using System.Globalization;
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.UI;
using Lumyte.UI.Charts;

namespace Lumyte.Documentation.Examples.Observatory;

/// <summary>Owns common replay, range and original-observation cursor state.</summary>
public sealed partial class ObservatoryDashboard
{
    private static IEnumerable<Rect2D> Plots(UiElement element, Vector2 parent)
    {
        Vector2 body = parent + new Vector2(element.Bounds.X + element.ContentBounds.X, element.Bounds.Y + element.ContentBounds.Y);
        if (element is LinePlotElement)
        {
            yield return new(body.X, body.Y, element.ContentSize.X, element.ContentSize.Y);
        }

        foreach (UiElement child in element.Children)
        {
            foreach (Rect2D rect in Plots(child, body))
            {
                yield return rect;
            }
        }
    }

    private static ChartViewport ConstrainRange(ChartViewport range)
    {
        double width = Math.Clamp(range.MaximumX - range.MinimumX, 5, ShopScenario.Duration);
        double minimum = Math.Clamp(range.MinimumX, 0, ShopScenario.Duration - width);
        return new(minimum, minimum + width, range.MinimumY, range.MaximumY);
    }

    private void Resize(Vector2 size)
    {
        _width = size.X;
        _height = size.Y;
        _responsive = true;
        _surface.SetViewport(size);
        _dirty = true;
    }

    private void Refresh()
    {
        if (_dirty)
        {
            _surface.Rebuild(Build());
            _dirty = false;
        }

        _surface.UpdateLayout();
    }

    private void Record(Canvas2D canvas)
    {
        Refresh();
        canvas.Save();
        canvas.Scale(new Vector2(_responsive ? 1 : 0.5f));
        _surface.Record(canvas);
        foreach (Rect2D plot in Plots(_surface.RootElement, Vector2.Zero))
        {
            canvas.DrawLine(new(plot.X, plot.Y), new(plot.X, plot.Y + plot.Height), _cyan, new StrokeStyle2D { Width = 1 });
            canvas.DrawLine(new(plot.X, plot.Y + plot.Height), new(plot.X + plot.Width, plot.Y + plot.Height), _cyan, new StrokeStyle2D { Width = 1 });
            foreach (ShopEvent marker in _source.Events)
            {
                if (marker.Second >= _minimum && marker.Second <= _maximum && (!_streaming || marker.Second <= _clock.Position))
                {
                    float markerX = plot.X + ((float)((marker.Second - _minimum) / (_maximum - _minimum)) * plot.Width);
                    canvas.DrawLine(new(markerX, plot.Y), new(markerX, plot.Y + plot.Height), _coral, new StrokeStyle2D { Width = 0.5f });
                }
            }

            if (_cursor >= _minimum && _cursor <= _maximum)
            {
                float x = plot.X + ((float)((_cursor - _minimum) / (_maximum - _minimum)) * plot.Width);
                canvas.DrawLine(new(x, plot.Y), new(x, plot.Y + plot.Height), _amber, new StrokeStyle2D { Width = 1 });
            }
        }

        canvas.Restore();
    }

    private void Seek(double seconds)
    {
        _clock.Seek(seconds);
        _cursor = _clock.Position;
        _lastSecond = (int)_clock.Position;
        _dirty = true;
        _revision++;
    }

    private void Advance(float seconds)
    {
        _clock.Advance(seconds);
        if ((int)_clock.Position != _lastSecond)
        {
            _lastSecond = (int)_clock.Position;
            _dirty = true;
            _revision++;
        }
    }

    private void SetRange(double minimum, double maximum)
    {
        ChartViewport normalized = ConstrainRange(new(minimum, maximum, 0, 1));
        _minimum = normalized.MinimumX;
        _maximum = normalized.MaximumX;
        _dirty = true;
        _revision++;
    }

    private void MoveCursor(Vector2 point)
    {
        Refresh();
        foreach (Rect2D plot in Plots(_surface.RootElement, Vector2.Zero))
        {
            if (point.X >= plot.X && point.X <= plot.X + plot.Width && point.Y >= plot.Y && point.Y <= plot.Y + plot.Height && plot.Width > 0)
            {
                _cursor = Math.Min(_streaming ? Math.Floor(_clock.Position) : ShopScenario.Duration, Math.Round(_minimum + (((point.X - plot.X) / plot.Width) * (_maximum - _minimum))));
                _revision++;
                return;
            }
        }
    }

    private void Input(UiInput value)
    {
        Refresh();
        UiInput scaled = value switch
        {
            UiPointerInput pointer => pointer with { Position = pointer.Position * new Vector2(_width / 320, _height / 180) },
            UiWheelInput wheel => wheel with { Position = wheel.Position * new Vector2(_width / 320, _height / 180), Delta = wheel.Delta * (_responsive ? 1 : 2) },
            _ => value,
        };
        if (scaled is UiPointerInput moved)
        {
            MoveCursor(moved.Position);
        }

        _surface.Dispatch(scaled);
    }

    private string Describe()
    {
        ShopSample selected = _source.Sample((int)Math.Clamp(_cursor, 0, ShopScenario.Duration));
        return string.Create(CultureInfo.InvariantCulture, $"DEMO DATA | Replay={_clock.Position:F2}s | Range={_minimum:F0}..{_maximum:F0}s | Cursor={selected.Second}s | req/s={selected.Requests:F0} | p95={selected.P95:F0}ms | Samples={_data.Samples.Count}") + (_responsive ? string.Create(CultureInfo.InvariantCulture, $" | Viewport={_width:F0}x{_height:F0} | Columns={(_width < 600 ? 1 : 2)}") : string.Empty);
    }
}
