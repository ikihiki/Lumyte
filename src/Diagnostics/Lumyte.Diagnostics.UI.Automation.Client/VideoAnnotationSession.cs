using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Lumyte.Diagnostics.UI.Automation.Contracts;

namespace Lumyte.Diagnostics.UI.Automation.Client;

internal sealed partial class VideoAnnotationSession(UiVideoRecordingOptions options, Action unregister, TimeProvider? clock = null) : IDisposable
{
    private readonly object _gate = new();
    private readonly ConditionalWeakTable<byte[], FrameHolder> _frames = new();
    private readonly List<Segment> _segments = [];
    private readonly Queue<Caption> _history = new();
    private readonly UiVideoAnnotationOptions _annotations = options.Annotations!;
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private Caption? _current;
    private string? _step;
    private Exception? _failure;
    private long _frame;
    private long _origin;
    private long _stepFrom;
    private bool _originSet;
    private int _disposed;

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            unregister();
        }
    }

    internal static void ValidateLabel(string label)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        if (label.Length > 128 || label.Any(char.IsControl))
        {
            throw new ArgumentException("Video labels must contain at most 128 printable characters.", nameof(label));
        }
    }

    internal static bool Matches(UiRemoteFrameMetadata frame, UiRemoteExecutionTarget target) => frame.SurfaceId == target.SurfaceId
        && frame.ViewportWidth == target.ViewportWidth && frame.ViewportHeight == target.ViewportHeight
        && Valid(target.Bounds) && target.Bounds.X + target.Bounds.Width <= frame.ViewportWidth && target.Bounds.Y + target.Bounds.Height <= frame.ViewportHeight && frame.ViewportWidth > 0 && frame.ViewportHeight > 0
        && double.IsFinite(frame.ViewportWidth) && double.IsFinite(frame.ViewportHeight)
        && frame.Targets.Any(candidate => candidate.ElementId == target.ElementId && candidate.SurfaceId == target.SurfaceId && candidate.Bounds == target.Bounds);

    internal static UiRemoteRect Project(UiRemoteRect bounds, UiRemoteFrameMetadata frame, int pixelWidth, int pixelHeight, int outputWidth, int outputHeight)
    {
        if (pixelWidth <= 0 || pixelHeight <= 0 || frame.ViewportWidth <= 0 || frame.ViewportHeight <= 0)
        {
            throw new InvalidDataException("Invalid screenshot dimensions.");
        }

        double scale = Math.Min((double)outputWidth / pixelWidth, (double)outputHeight / pixelHeight);
        double x = scale * pixelWidth / frame.ViewportWidth;
        double y = scale * pixelHeight / frame.ViewportHeight;
        return new(((outputWidth - (pixelWidth * scale)) / 2) + (bounds.X * x), ((outputHeight - (pixelHeight * scale)) / 2) + (bounds.Y * y), bounds.Width * x, bounds.Height * y);
    }

    internal static string Escape(string value) => value.Replace("\\", "＼", StringComparison.Ordinal).Replace("{", "｛", StringComparison.Ordinal).Replace("}", "｝", StringComparison.Ordinal).Replace("\r", string.Empty, StringComparison.Ordinal).Replace("\n", "\\N", StringComparison.Ordinal);

    internal void SetStep(string? label)
    {
        lock (_gate)
        {
            _step = label;
            _stepFrom = EventFrame();
        }
    }

    internal void Fail(Exception error)
    {
        lock (_gate)
        {
            _failure ??= error;
        }
    }

    internal bool Includes(string kind) => kind is "expect" or "expect-value" ? (_annotations.Show & UiVideoAnnotationFeatures.AssertionText) != 0 : (_annotations.Show & (UiVideoAnnotationFeatures.ActionText | UiVideoAnnotationFeatures.TargetOutline | UiVideoAnnotationFeatures.ClickIndicator)) != 0;

    internal void Started(string kind, string? label)
    {
        lock (_gate)
        {
            _current = new(ShowsText(kind) ? Name(kind, label) + "：要求送信" : string.Empty, null, null, EventFrame(), long.MaxValue, _step);
        }
    }

    internal void Completed(string kind, string? label, string state, UiRemoteExecutionInfo? info)
    {
        lock (_gate)
        {
            UiRemoteExecutionEvent? executed = info?.Events.LastOrDefault(item => item.Kind == "fill" && item.Phase == "applied")
                ?? info?.Events.LastOrDefault(item => item.Kind == "pointer" && item.Phase == "dispatched-down")
                ?? info?.Events.LastOrDefault(item => item.Kind == "key" && item.Phase == "dispatched-down")
                ?? info?.Events.LastOrDefault(item => item.Kind == "verification" && item.Phase == "succeeded");
            if (info is { DroppedEvents: > 0 })
            {
                executed = null;
            }

            string result = state == "Succeeded" ? "完了" : state is "Canceled" or "TimedOut" ? "取消・期限切れ" : "失敗・結果不明";
            string key = executed is { Kind: "key" } ? " [" + DisplayModifiers(executed.Modifiers) + DisplayKey(executed.Key) + "]" : string.Empty;
            long from = EventFrame();
            long until = from + (long)Math.Ceiling(_annotations.ResultDisplayDuration.TotalSeconds * options.FramesPerSecond);
            _current = new(ShowsText(kind) ? "実行結果：" + Name(kind, label) + key + "：" + result : string.Empty, executed?.Target, executed?.Kind == "pointer" ? executed.Position : null, from, until, _step);
            if (_current.Text.Length != 0)
            {
                if (_history.Count == 3)
                {
                    _history.Dequeue();
                }

                _history.Enqueue(_current);
            }
        }
    }

    internal void RememberFrame(byte[] png, UiRemoteFrameMetadata? frame)
    {
        lock (_gate)
        {
            var holder = new FrameHolder(frame);
            _frames.Add(png, holder);
            holder.Pointer = PointerDrawing(EventFrame(), png);
        }
    }

    internal void RecordFrame(ReadOnlyMemory<byte> png)
    {
        lock (_gate)
        {
            if (!_originSet)
            {
                _origin = _clock.GetTimestamp();
                _originSet = true;
            }

            long index = _frame++;
            Caption? caption = _current is { } current && index >= current.From && index <= current.Until ? current : null;
            while (_history.TryPeek(out Caption? first) && first.Until < index)
            {
                _history.Dequeue();
            }

            var lines = _history.Where(item => item.From <= index).Select(item => item.Text).ToList();
            if (caption is { Text.Length: > 0 } && lines.LastOrDefault() != caption.Text)
            {
                lines.Add(caption.Text);
            }

            string? step = caption?.Step ?? (index >= _stepFrom ? _step : null);
            string text = (step is null ? string.Empty : step + "\n") + string.Join("\n", lines);
            UiRemoteRect? outline = null;
            UiRemotePoint? click = null;
            if (caption?.Target is { } target && MemoryMarshal.TryGetArray(png, out ArraySegment<byte> array)
                && array.Array is { } bytes && _frames.TryGetValue(bytes, out FrameHolder? holder) && holder.Frame is { } frame && Matches(frame, target)
                && png.Length >= 24)
            {
                int width = checked((int)BinaryPrimitives.ReadUInt32BigEndian(png.Span[16..]));
                int height = checked((int)BinaryPrimitives.ReadUInt32BigEndian(png.Span[20..]));
                if ((_annotations.Show & UiVideoAnnotationFeatures.TargetOutline) != 0)
                {
                    outline = Project(target.Bounds, frame, width, height, options.Width, options.Height);
                }

                if ((_annotations.Show & UiVideoAnnotationFeatures.ClickIndicator) != 0 && caption.Position is { } point && Contains(target.Bounds, point))
                {
                    UiRemoteRect projected = Project(new(point.X, point.Y, 0, 0), frame, width, height, options.Width, options.Height);
                    click = new(projected.X, projected.Y);
                }
            }

            var next = new Segment(index, index + 1, text, outline, click, RecordedPointer(png));
            if (_segments.LastOrDefault() is { } previous && previous.Text == next.Text && previous.Bounds == next.Bounds && previous.Point == next.Point && previous.Pointer == next.Pointer)
            {
                _segments[^1] = previous with { End = index + 1 };
            }
            else if (_segments.Count < 4096)
            {
                _segments.Add(next);
            }
            else
            {
                _failure ??= new IOException("Video annotation capacity exceeded.");
            }
        }
    }

    internal void WriteAss(string path)
    {
        lock (_gate)
        {
            if (_failure is not null)
            {
                throw new IOException("Video annotation information was incomplete; no annotated output was published.", _failure);
            }

            var text = new StringBuilder(FormattableString.Invariant($"[Script Info]\nScriptType: v4.00+\nPlayResX: {options.Width}\nPlayResY: {options.Height}\nWrapStyle: 2\n\n[V4+ Styles]\nFormat: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, OutlineColour, BackColour, Bold, Italic, Underline, StrikeOut, ScaleX, ScaleY, Spacing, Angle, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, Encoding\nStyle: Default,Noto Sans CJK JP,24,&H00FFFFFF,&H000000FF,&H00101010,&HA0000000,0,0,0,0,100,100,0,0,3,3,0,2,16,16,16,1\nStyle: Geometry,Noto Sans CJK JP,24,&HFFFFFFFF,&H000000FF,&H0000FFFF,&HFF000000,0,0,0,0,100,100,0,0,1,3,0,7,0,0,0,1\n\n[Events]\nFormat: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text\n"));
            foreach (Segment segment in _segments)
            {
                if (segment.Text.Length != 0)
                {
                    Add(2, Escape(segment.Text));
                }

                if (segment.Bounds is { } b)
                {
                    Add(0, "{\\an7\\pos(0,0)\\p1\\bord3\\shad0\\1a&HFF&\\3c&H00FFFF&\\3a&H00&}" + FormattableString.Invariant($"m {b.X:F2} {b.Y:F2} l {b.X + b.Width:F2} {b.Y:F2} {b.X + b.Width:F2} {b.Y + b.Height:F2} {b.X:F2} {b.Y + b.Height:F2} {b.X:F2} {b.Y:F2}"));
                }

                if (segment.Point is { } point)
                {
                    const double Radius = 12;
                    const double Control = Radius * 0.5522847498;
                    double x = point.X;
                    double y = point.Y;
                    Add(1, "{\\an7\\pos(0,0)\\p1\\bord3\\shad0\\1a&HFF&\\3c&H0080FF&\\3a&H00&}" + FormattableString.Invariant($"m {x + Radius:F2} {y:F2} b {x + Radius:F2} {y + Control:F2} {x + Control:F2} {y + Radius:F2} {x:F2} {y + Radius:F2} {x - Control:F2} {y + Radius:F2} {x - Radius:F2} {y + Control:F2} {x - Radius:F2} {y:F2} {x - Radius:F2} {y - Control:F2} {x - Control:F2} {y - Radius:F2} {x:F2} {y - Radius:F2} {x + Control:F2} {y - Radius:F2} {x + Radius:F2} {y - Control:F2} {x + Radius:F2} {y:F2}"));
                }

                if (segment.Pointer is { } pointer)
                {
                    foreach (string drawing in pointer.Split('\n'))
                    {
                        Add(1, drawing);
                    }
                }

                void Add(int layer, string value) => text.AppendLine(FormattableString.Invariant($"Dialogue: {layer},{Time(segment.Start)},{Time(segment.End)},{(layer == 2 ? "Default" : "Geometry")},,0,0,0,,{value}"));
            }

            File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
        }
    }

    private static bool Valid(UiRemoteRect b) => double.IsFinite(b.X) && double.IsFinite(b.Y) && double.IsFinite(b.Width) && double.IsFinite(b.Height) && b.X >= 0 && b.Y >= 0 && b.Width >= 0 && b.Height >= 0;

    private static bool Contains(UiRemoteRect b, UiRemotePoint p) => double.IsFinite(p.X) && double.IsFinite(p.Y) && p.X >= b.X && p.Y >= b.Y && p.X < b.X + b.Width && p.Y < b.Y + b.Height;

    private static string DisplayModifiers(string value) => string.Concat(value.Split(',', StringSplitOptions.TrimEntries).Where(part => part is "Control" or "Shift" or "Alt" or "Meta").Select(part => part + "+"));

    private static string DisplayKey(string key) => key is "Enter" or "Tab" or "Escape" or "Backspace" or "Delete" or "Home" or "End" or "PageUp" or "PageDown" or "Left" or "Right" or "Up" or "Down" or "ArrowLeft" or "ArrowRight" or "ArrowUp" or "ArrowDown" ? key : "キー非表示";

    private static string Name(string kind, string? label)
    {
        string operation = kind switch
        {
            "click" => "クリック",
            "fill" => "文字入力（内容非表示）",
            "press" => "キー入力",
            "focus" => "フォーカス",
            "scroll" => "スクロール",

            "expect" or "expect-value" => "状態の確認",
            "check" => "チェック",
            "uncheck" => "チェック解除",
            "select-option" => "選択",
            "expand" => "展開",
            "collapse" => "折り畳み",
            _ => "UI操作",
        };
        return (label is null ? string.Empty : label + "：") + operation;
    }

    private bool ShowsText(string kind) => (_annotations.Show & (kind is "expect" or "expect-value" ? UiVideoAnnotationFeatures.AssertionText : UiVideoAnnotationFeatures.ActionText)) != 0;

    private long EventFrame() => Math.Max(_frame, _originSet ? (long)Math.Ceiling(_clock.GetElapsedTime(_origin).TotalSeconds * options.FramesPerSecond) : 0);

    private string Time(long frame)
    {
        long centiseconds = (frame * 100) / options.FramesPerSecond;
        return FormattableString.Invariant($"{centiseconds / 360000}:{(centiseconds / 6000) % 60:00}:{(centiseconds / 100) % 60:00}.{centiseconds % 100:00}");
    }

    private sealed record FrameHolder(UiRemoteFrameMetadata? Frame)
    {
        internal string? Pointer { get; set; }
    }

    private sealed record Caption(string Text, UiRemoteExecutionTarget? Target, UiRemotePoint? Position, long From, long Until, string? Step);

    private sealed record Segment(long Start, long End, string Text, UiRemoteRect? Bounds, UiRemotePoint? Point, string? Pointer);
}
