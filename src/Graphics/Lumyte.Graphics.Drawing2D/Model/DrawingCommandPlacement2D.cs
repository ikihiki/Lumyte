using System.Numerics;

namespace Lumyte.Graphics.Drawing2D;

internal readonly record struct DrawingCommandPlacement2D(DrawingCommand2D Command, DrawingState2D State, Matrix3x2 ToParent, Matrix3x2 Parent)
{
    internal DrawingCommand2D Resolve()
    {
        StrokeStyle2D? style = Command switch { StrokePathCommand2D stroke => stroke.Style, DrawLineCommand2D line => line.Style, _ => null };
        if (style?.MetricSpace != StrokeMetricSpace2D.ContentParent)
        {
            return ReferenceEquals(State, Command.State) ? Command : Command with { State = State };
        }

        Matrix3x2 local = Command.State.Transform * ToParent;
        double a = ((double)local.M11 * local.M11) + ((double)local.M12 * local.M12);
        double b = ((double)local.M21 * local.M21) + ((double)local.M22 * local.M22);
        double dot = ((double)local.M11 * local.M21) + ((double)local.M12 * local.M22);
        if (a > 0 && Math.Abs(a - b) <= a * 0.000001 && Math.Abs(dot) <= a * 0.000001)
        {
            StrokeStyle2D normalized = style with { Width = (float)(style.Width / Math.Sqrt(a)), MetricSpace = StrokeMetricSpace2D.Local };
            ModelValidation2D.Stroke(normalized, nameof(style));
            return Command switch
            {
                StrokePathCommand2D stroke => stroke with { Style = normalized, State = State },
                DrawLineCommand2D line => line with { Style = normalized, State = State },
                _ => throw new InvalidOperationException(),
            };
        }

        Matrix3x2 linear = local;
        linear.Translation = Vector2.Zero;
        DrawingState2D state = State with { Transform = Matrix3x2.CreateTranslation(local.Translation) * Parent };
        StrokeStyle2D localStyle = style with { MetricSpace = StrokeMetricSpace2D.Local };
        if (Command is DrawLineCommand2D sourceLine)
        {
            return sourceLine with { Start = Vector2.Transform(sourceLine.Start, linear), End = Vector2.Transform(sourceLine.End, linear), Paint = PaintGraph2D.Transform(linear, sourceLine.Paint), Style = localStyle, State = state };
        }

        var source = (StrokePathCommand2D)Command;
        Path2D path = new(source.Path.Segments.Select(segment => segment with { P0 = Vector2.Transform(segment.P0, linear), P1 = Vector2.Transform(segment.P1, linear), P2 = Vector2.Transform(segment.P2, linear) }), source.Path.OptimizationHints);
        return source with { Path = path, Paint = PaintGraph2D.Transform(linear, source.Paint), Style = localStyle, State = state };
    }
}
