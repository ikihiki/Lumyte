using System.Numerics;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.UI.Charts;

internal sealed partial class ChartNavigator
{
    private ChartViewport? _declaration;
    private Drag? _drag;
    private ChartNavigation? _options;
    private bool _panning;

    internal ChartViewport? Viewport { get; private set; }

    internal ChartViewport Prepare(ChartViewport declaration) => declaration != _declaration ? declaration : Viewport ?? declaration;

    internal void Commit(ChartViewport declaration, ChartViewport viewport, ChartNavigation? options)
    {
        if ((declaration != _declaration && declaration != Viewport) || options != _options)
        {
            Cancel();
        }

        _options = options;
        _declaration = declaration;
        Viewport = viewport;
    }

    internal void Cancel()
    {
        _drag = null;
        _panning = false;
        _touches.Clear();
        _touchGesture = null;
        _touchPanning = false;
    }

    internal UiInputResult Input(in UiInputContext context, ChartNavigation? options, Rect2D plot, Action<ChartViewport> changed)
    {
        if (context.Input is UiFocusLostInput or UiFocusChangedInput { IsFocused: false }
            || (context.Input is UiPointerInput { Phase: UiPointerPhase.Cancel } cancelled && (cancelled.PointerId == _drag?.Id || _touches.ContainsKey(cancelled.PointerId))))
        {
            StopTouches(in context);
            Cancel();
            return UiInputResult.Unhandled;
        }

        if (context.IsCaptured && _drag is null && context.Input is UiPointerInput orphan && !_touches.ContainsKey(orphan.PointerId))
        {
            context.ReleasePointerCapture();
        }

        if (options is null || Viewport is not { } current)
        {
            StopTouches(in context);
            Cancel();
            if (context.IsCaptured)
            {
                context.ReleasePointerCapture();
            }

            return UiInputResult.Unhandled;
        }

        if (context.Input is UiWheelInput wheel && context.PointerPosition is { } anchor && Contains(plot, anchor) && options.ZoomAxes != ChartNavigationAxes.None && wheel.Delta.Y != 0)
        {
            double factor = Math.Exp(Math.Clamp(wheel.Delta.Y * options.ZoomSensitivity, -20, 20));
            double x = (anchor.X - plot.X) / plot.Width;
            double y = 1 - ((anchor.Y - plot.Y) / plot.Height);
            double minimumX = current.MinimumX, maximumX = current.MaximumX;
            double minimumY = current.MinimumY, maximumY = current.MaximumY;
            if ((options.ZoomAxes & ChartNavigationAxes.X) != 0)
            {
                Zoom(ref minimumX, ref maximumX, x, factor);
            }

            if ((options.ZoomAxes & ChartNavigationAxes.Y) != 0)
            {
                Zoom(ref minimumY, ref maximumY, y, factor);
            }

            if (_drag is { } captured)
            {
                context.ReleasePointerCapture(captured.Id);
            }

            StopTouches(in context);
            Cancel();
            return Publish(minimumX, maximumX, minimumY, maximumY, changed) ? UiInputResult.Handled : UiInputResult.Unhandled;
        }

        if (context.Input is UiPointerInput { Device: UiPointerDevice.Touch } contact && context.PointerPosition is { } touchPosition)
        {
            return Touch(in context, options, plot, contact, touchPosition, changed);
        }

        if (_touches.Count != 0)
        {
            return UiInputResult.Unhandled;
        }

        if (context.Input is not UiPointerInput { Device: UiPointerDevice.Mouse } pointer || context.PointerPosition is not { } position)
        {
            return UiInputResult.Unhandled;
        }

        if (pointer.Phase == UiPointerPhase.Down && options.PanAxes != ChartNavigationAxes.None && Contains(plot, position) && _drag is null && context.CapturePointer())
        {
            _drag = new(pointer.PointerId, position, plot, current);
            context.RequestFocus(reveal: false);
            return UiInputResult.Handled;
        }

        if (_drag is not { } drag || drag.Id != pointer.PointerId)
        {
            return UiInputResult.Unhandled;
        }

        if (pointer.Phase == UiPointerPhase.Up)
        {
            Cancel();
            return UiInputResult.Handled;
        }

        if (pointer.Phase != UiPointerPhase.Move || !context.IsCaptured)
        {
            return UiInputResult.Unhandled;
        }

        Vector2 delta = position - drag.Start;
        if (!_panning && delta.LengthSquared() < 16)
        {
            return UiInputResult.Handled;
        }

        _panning = true;
        double dx = (options.PanAxes & ChartNavigationAxes.X) != 0 ? -(double)delta.X / drag.Plot.Width * (drag.Viewport.MaximumX - drag.Viewport.MinimumX) : 0;
        double dy = (options.PanAxes & ChartNavigationAxes.Y) != 0 ? (double)delta.Y / drag.Plot.Height * (drag.Viewport.MaximumY - drag.Viewport.MinimumY) : 0;
        Publish(drag.Viewport.MinimumX + dx, drag.Viewport.MaximumX + dx, drag.Viewport.MinimumY + dy, drag.Viewport.MaximumY + dy, changed);
        return UiInputResult.Handled;
    }

    private static bool Contains(Rect2D plot, Vector2 point) => plot.Width > 0 && plot.Height > 0 && point.X >= plot.X && point.X <= plot.X + plot.Width && point.Y >= plot.Y && point.Y <= plot.Y + plot.Height;

    private static void Zoom(ref double minimum, ref double maximum, double fraction, double factor)
    {
        double span = maximum - minimum;
        double anchor = minimum + (fraction * span);
        double nextSpan = span * factor;
        minimum = anchor - (fraction * nextSpan);
        maximum = anchor + ((1 - fraction) * nextSpan);
    }

    private bool Publish(double minimumX, double maximumX, double minimumY, double maximumY, Action<ChartViewport> changed)
    {
        if (!double.IsFinite(minimumX) || !double.IsFinite(maximumX) || maximumX <= minimumX || !double.IsFinite(maximumX - minimumX)
            || !double.IsFinite(minimumY) || !double.IsFinite(maximumY) || maximumY <= minimumY || !double.IsFinite(maximumY - minimumY))
        {
            return false;
        }

        var next = new ChartViewport(minimumX, maximumX, minimumY, maximumY);
        if (_options?.ConstrainViewport is { } constrain)
        {
            next = constrain(next) ?? throw new InvalidOperationException("A viewport constraint returned null.");
        }

        if (next == Viewport)
        {
            return false;
        }

        Viewport = next;
        changed(next);
        return true;
    }

    private sealed record Drag(long Id, Vector2 Start, Rect2D Plot, ChartViewport Viewport);
}
