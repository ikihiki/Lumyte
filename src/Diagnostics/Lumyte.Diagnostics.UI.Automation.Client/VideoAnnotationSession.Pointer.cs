using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Lumyte.Diagnostics.UI.Automation.Contracts;

namespace Lumyte.Diagnostics.UI.Automation.Client;

internal sealed partial class VideoAnnotationSession
{
    private readonly Queue<PointerObservation> _pointerObservations = new();
    private readonly Queue<UiRemotePoint> _pointerTrail = new();
    private PointerObservation? _pointer;
    private bool _pointerPressed;

    internal void ObservePointer(UiRemoteExecutionTarget target, UiRemotePoint position, UiVideoPointerPhase phase)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(position);
        if (!Enum.IsDefined(phase) || !Valid(target.Bounds) || target.SurfaceId == Guid.Empty
            || string.IsNullOrEmpty(target.ElementId) || target.ElementId.Length > 32
            || !double.IsFinite(target.ViewportWidth) || !double.IsFinite(target.ViewportHeight)
            || target.ViewportWidth <= 0 || target.ViewportHeight <= 0
            || !double.IsFinite(position.X) || !double.IsFinite(position.Y))
        {
            throw new ArgumentException("Pointer observations require finite actual geometry and a valid phase.");
        }

        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed != 0, this);
            if ((_annotations.Show & UiVideoAnnotationFeatures.PointerTrail) == 0)
            {
                throw new InvalidOperationException("Enable PointerTrail before reporting pointer observations.");
            }

            if (_pointerObservations.Count == 4096)
            {
                _failure ??= new IOException("Pointer annotation capacity exceeded.");
                throw _failure;
            }

            _pointerObservations.Enqueue(new(EventFrame(), target, position, phase));
        }
    }

    private string? RecordedPointer(ReadOnlyMemory<byte> png) => MemoryMarshal.TryGetArray(png, out ArraySegment<byte> array)
        && array.Array is { } bytes && _frames.TryGetValue(bytes, out FrameHolder? holder) ? holder.Pointer : null;

    private string? PointerDrawing(long index, ReadOnlyMemory<byte> png)
    {
        while (_pointerObservations.TryPeek(out PointerObservation? next) && next.Frame <= index)
        {
            _pointerObservations.Dequeue();
            if (_pointer?.Target != next.Target || next.Phase is UiVideoPointerPhase.Down or UiVideoPointerPhase.Cancel)
            {
                _pointerTrail.Clear();
            }

            _pointer = next;
            if (next.Phase == UiVideoPointerPhase.Cancel)
            {
                _pointerPressed = false;
                _pointer = null;
                continue;
            }

            if (next.Phase == UiVideoPointerPhase.Down)
            {
                _pointerPressed = true;
            }

            if (_pointerPressed)
            {
                if (_pointerTrail.Count == 16)
                {
                    _pointerTrail.Dequeue();
                }

                _pointerTrail.Enqueue(next.Position);
            }

            if (next.Phase == UiVideoPointerPhase.Up)
            {
                _pointerPressed = false;
            }
        }

        if (_pointer is not { } pointer || index - pointer.Frame > options.FramesPerSecond * 2
            || !MemoryMarshal.TryGetArray(png, out ArraySegment<byte> array) || array.Array is not { } bytes
            || !_frames.TryGetValue(bytes, out FrameHolder? holder) || holder.Frame is not { } frame
            || !Matches(frame, pointer.Target) || png.Length < 24
            || !Contains(new(0, 0, frame.ViewportWidth, frame.ViewportHeight), pointer.Position))
        {
            return null;
        }

        int width = checked((int)BinaryPrimitives.ReadUInt32BigEndian(png.Span[16..]));
        int height = checked((int)BinaryPrimitives.ReadUInt32BigEndian(png.Span[20..]));
        UiRemotePoint Map(UiRemotePoint p)
        {
            UiRemoteRect projected = Project(new(p.X, p.Y, 0, 0), frame, width, height, options.Width, options.Height);
            return new(projected.X, projected.Y);
        }

        UiRemotePoint point = Map(pointer.Position);

        // Orange means pressed; cyan means released. All ASS coordinates are numeric, never caller text.
        string color = _pointerPressed ? "0080FF" : "FFFF00";
        string style = @"{\an7\pos(0,0)\p1\bord2\shad0\1c&H" + color + @"&\3c&H101010&\1a&H00&}";
        string trail = string.Empty;
        if (_pointerPressed || pointer.Phase == UiVideoPointerPhase.Up)
        {
            UiRemotePoint[] points = _pointerTrail.Where(p => Contains(new(0, 0, frame.ViewportWidth, frame.ViewportHeight), p)).Select(Map).ToArray();
            if (points.Length > 1)
            {
                trail = @"{\an7\pos(0,0)\p1\bord2\shad0\1a&HFF&\3c&H0080FF&}" +
                    FormattableString.Invariant($"m {points[0].X:F2} {points[0].Y:F2} l ") +
                    string.Join(" ", points.Skip(1).Select(p => FormattableString.Invariant($"{p.X:F2} {p.Y:F2}"))) + Environment.NewLine;
            }
        }

        return trail + style + FormattableString.Invariant($"m {point.X:F2} {point.Y:F2} l {point.X + 5:F2} {point.Y + 24:F2} {point.X + 11:F2} {point.Y + 16:F2} {point.X + 22:F2} {point.Y + 16:F2} {point.X:F2} {point.Y:F2}");
    }

    private sealed record PointerObservation(long Frame, UiRemoteExecutionTarget Target, UiRemotePoint Position, UiVideoPointerPhase Phase);
}
