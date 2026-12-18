using System.Numerics;
using System.Text;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Documentation.Drawing2D.Browser;

// The offline map and SVG lessons use only solid fills and strokes. Export
// the recorded paths (including clips), never markup or the source document.
internal sealed record VectorShape(
    string Path,
    float[] Matrix,
    string Rule,
    string? Color = null,
    float Width = 0,
    string? Cap = null,
    string? Join = null,
    float Miter = 4,
    VectorShape[]? Clips = null)
{
    internal static bool Supports(string key) => key is "playground:drawing2d/map" or "playground:drawing2d/map-view" or "playground:drawing2d/svg";

    internal static VectorShape[] Record(DrawList2D drawing)
    {
        var shapes = new List<VectorShape>();
        foreach (DrawingCommand2D command in drawing.Commands)
        {
            VectorShape[] clips = command.State.Clip.Elements.Select(clip =>
                clip.UnionWithPrevious
                    ? throw new NotSupportedException("Unsupported union clip.")
                    : new VectorShape(Data(clip.Path), Transform(clip.Transform), RuleName(clip.Rule))).ToArray();
            float[] matrix = Transform(command.State.Transform);
            shapes.Add(command switch
            {
                FillRectCommand2D rect => new(Box(rect.Rect), matrix, "nonzero", MotionShape.FillColor(rect.Paint), Clips: clips),
                FillPathCommand2D fill => new(Data(fill.Path), matrix, RuleName(fill.Rule), MotionShape.FillColor(fill.Paint), Clips: clips),
                StrokePathCommand2D line => new(
                    Data(line.Path),
                    matrix,
                    "nonzero",
                    MotionShape.FillColor(line.Paint),
                    line.Style.Width,
                    line.Style.Cap.ToString().ToLowerInvariant(),
                    line.Style.Join.ToString().ToLowerInvariant(),
                    line.Style.MiterLimit,
                    clips),
                _ => throw new NotSupportedException($"Unsupported vector command: {command.GetType().Name}"),
            });
        }

        return [.. shapes];
    }

    private static string RuleName(FillRule2D rule) => rule == FillRule2D.EvenOdd ? "evenodd" : "nonzero";

    private static float[] Transform(Matrix3x2 m) => [m.M11, m.M12, m.M21, m.M22, m.M31, m.M32];

    private static string Box(Rect2D r) => FormattableString.Invariant($"M{r.X} {r.Y}h{r.Width}v{r.Height}h{-r.Width}Z");

    private static string Data(Path2D path)
    {
        var data = new StringBuilder();
        foreach (PathSegment2D segment in path.Segments)
        {
            data.Append(segment.Verb switch
            {
                PathVerb2D.Move => FormattableString.Invariant($"M{segment.P0.X} {segment.P0.Y}"),
                PathVerb2D.Line => FormattableString.Invariant($"L{segment.P0.X} {segment.P0.Y}"),
                PathVerb2D.Quadratic => FormattableString.Invariant($"Q{segment.P0.X} {segment.P0.Y} {segment.P1.X} {segment.P1.Y}"),
                PathVerb2D.Cubic => FormattableString.Invariant($"C{segment.P0.X} {segment.P0.Y} {segment.P1.X} {segment.P1.Y} {segment.P2.X} {segment.P2.Y}"),
                PathVerb2D.Close => "Z",
                _ => throw new NotSupportedException("Unsupported path segment."),
            });
        }

        return data.ToString();
    }
}
