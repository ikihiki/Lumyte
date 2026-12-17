using System.Numerics;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.UI.Charts;

internal sealed partial class ChartNavigator
{
    private readonly Dictionary<long, Vector2> _touches = [];
    private TouchGesture? _touchGesture;
    private bool _touchPanning;

    private static double Distance(Vector2 first, Vector2 second)
    {
        double x = (double)first.X - second.X, y = (double)first.Y - second.Y;
        return Math.Sqrt((x * x) + (y * y));
    }

    private static void Transform(ref double minimum, ref double maximum, double start, double current, double factor, bool pan, bool zoom)
    {
        double span = maximum - minimum;
        double anchor = minimum + (start * span);
        double next = zoom ? span * factor : span;
        double fraction = pan ? current : start;
        if (!pan && !zoom)
        {
            return;
        }

        minimum = anchor - (fraction * next);
        maximum = anchor + ((1 - fraction) * next);
    }

    private void StopTouches(in UiInputContext context)
    {
        long[] pointers = _touches.Keys.ToArray();
        _touches.Clear();
        _touchGesture = null;
        _touchPanning = false;
        foreach (long id in pointers)
        {
            context.ReleasePointerCapture(id);
        }
    }

    private void RebaseTouches(Rect2D plot)
    {
        Vector2[] points = _touches.Values.ToArray();
        if (points.Length == 0 || Viewport is not { } viewport)
        {
            _touchGesture = null;
            return;
        }

        Vector2 center = points.Length == 1 ? points[0] : (points[0] / 2) + (points[1] / 2);
        double distance = points.Length == 1 ? 0 : Distance(points[0], points[1]);
        _touchGesture = new(plot, viewport, center, distance);
        _touchPanning = false;
    }

    private UiInputResult Touch(in UiInputContext context, ChartNavigation options, Rect2D plot, UiPointerInput pointer, Vector2 position, Action<ChartViewport> changed)
    {
        if (pointer.Phase == UiPointerPhase.Down)
        {
            if (_touches.Count >= 2 && Contains(plot, position))
            {
                return UiInputResult.Handled;
            }

            if (_drag is not null || _touches.ContainsKey(pointer.PointerId) || !Contains(plot, position)
                || (options.PanAxes == ChartNavigationAxes.None && options.ZoomAxes == ChartNavigationAxes.None) || !context.CapturePointer())
            {
                return UiInputResult.Unhandled;
            }

            _touches.Add(pointer.PointerId, position);
            RebaseTouches(plot);
            context.RequestFocus(reveal: false);
            return UiInputResult.Handled;
        }

        if (!_touches.ContainsKey(pointer.PointerId))
        {
            return UiInputResult.Unhandled;
        }

        if (pointer.Phase == UiPointerPhase.Up)
        {
            _touches.Remove(pointer.PointerId);
            RebaseTouches(plot);
            return UiInputResult.Handled;
        }

        if (pointer.Phase != UiPointerPhase.Move || !context.IsCaptured || _touchGesture is not { } gesture)
        {
            return UiInputResult.Unhandled;
        }

        _touches[pointer.PointerId] = position;
        Vector2[] points = _touches.Values.ToArray();
        Vector2 center = points.Length == 1 ? points[0] : (points[0] / 2) + (points[1] / 2);
        if (points.Length == 1 && !_touchPanning && Vector2.DistanceSquared(center, gesture.Center) < 16)
        {
            return UiInputResult.Handled;
        }

        _touchPanning = true;
        double factor = 1;
        if (points.Length == 2)
        {
            double distance = Distance(points[0], points[1]);
            if (distance < 1 || gesture.Distance < 1)
            {
                RebaseTouches(plot);
                return UiInputResult.Handled;
            }

            factor = gesture.Distance / distance;
        }

        double minimumX = gesture.Viewport.MinimumX, maximumX = gesture.Viewport.MaximumX;
        double minimumY = gesture.Viewport.MinimumY, maximumY = gesture.Viewport.MaximumY;
        Transform(ref minimumX, ref maximumX, ((double)gesture.Center.X - gesture.Plot.X) / gesture.Plot.Width, ((double)center.X - gesture.Plot.X) / gesture.Plot.Width, factor, (options.PanAxes & ChartNavigationAxes.X) != 0, points.Length == 2 && (options.ZoomAxes & ChartNavigationAxes.X) != 0);
        Transform(ref minimumY, ref maximumY, 1 - (((double)gesture.Center.Y - gesture.Plot.Y) / gesture.Plot.Height), 1 - (((double)center.Y - gesture.Plot.Y) / gesture.Plot.Height), factor, (options.PanAxes & ChartNavigationAxes.Y) != 0, points.Length == 2 && (options.ZoomAxes & ChartNavigationAxes.Y) != 0);
        Publish(minimumX, maximumX, minimumY, maximumY, changed);
        return UiInputResult.Handled;
    }

    private sealed record TouchGesture(Rect2D Plot, ChartViewport Viewport, Vector2 Center, double Distance);
}
