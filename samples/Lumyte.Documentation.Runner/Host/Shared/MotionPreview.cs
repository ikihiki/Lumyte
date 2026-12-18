using System.Numerics;
using Lumyte.Core.Time;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Documentation.Examples;

/// <summary>Supplies a seekable clock and a comparison switch for the animation lessons.</summary>
public static class MotionPreview
{
    /// <summary>Samples once per time or option change, never on redraw alone.</summary>
    /// <param name="duration">Length of the displayed interval.</param>
    /// <param name="start">Initial still frame in seconds.</param>
    /// <param name="option">Label for the alternate input to the sample function.</param>
    /// <param name="sample">Maps the selected time and option to two observable values.</param>
    /// <param name="draw">Draws those values at 320 by 180 logical units.</param>
    /// <param name="describe">Explains the current values, including their units.</param>
    /// <returns>An independently playable example, initially paused.</returns>
    public static DrawingExample2D Create(
        Duration duration,
        double start,
        string option,
        Func<Duration, bool, Vector2> sample,
        Action<Canvas2D, Vector2> draw,
        Func<Vector2, string> describe)
    {
        double end = duration.TotalSeconds;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(end);
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(start, end);
        double position = start;
        double speed = 1;
        bool alternate = false;
        bool playing = false;
        int revision = 0;
        Vector2 value = sample(Duration.FromSeconds(position), alternate);

        void Evaluate(double seconds)
        {
            position = Math.Clamp(seconds, 0, end);
            value = sample(Duration.FromSeconds(position), alternate);
            revision++;
        }

        void Seek(double seconds)
        {
            playing = false;
            Evaluate(seconds);
        }

        void Toggle()
        {
            if (!playing && position >= end)
            {
                Evaluate(0);
            }

            playing = !playing;
            revision++;
        }

        return new DrawingExample2D(
            record: canvas => draw(canvas, value),
            snapshot: () => new DrawingExampleState(value, SRgba<float>.Orange, revision),
            click: Toggle,
            advance: (_, seconds) =>
            {
                if (playing)
                {
                    Evaluate(position + (seconds * speed));
                    playing = position < end;
                }
            },
            playing: () => playing,
            caption: () => describe(value),
            timeline: new DrawingTimeline(end, () => position, Seek, rate => speed = rate)
            {
                OptionLabel = option,
                SetOption = enabled =>
                {
                    alternate = enabled;
                    Seek(position);
                },
            });
    }
}
