using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Mathematics.Geometry;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

// Screen-space work estimates affect batching only. The renderer owns the exact clip and painter order.
internal static class DrawingTilePartition2D
{
    private const int EdgeBudget = 24000;
    private const uint MinimumEdge = 160;

    internal static ScissorRect[] Plan(uint width, uint height, IReadOnlyList<DrawingSceneEntry2D> entries, CancellationToken token)
    {
        var region = new ScissorRect(0, 0, width, height);
        if (Math.Max(width, height) < MinimumEdge * 2)
        {
            return [region];
        }

        Work[] work = Measure(entries, token).ToArray();
        var tiles = new List<ScissorRect>();
        Split(region, work, tiles, token);
        return tiles.ToArray();
    }

    private static IEnumerable<Work> Measure(IReadOnlyList<DrawingSceneEntry2D> entries, CancellationToken token)
    {
        foreach (DrawingSceneEntry2D entry in entries)
        {
            token.ThrowIfCancellationRequested();
            if (!entry.Visible)
            {
                continue;
            }

            foreach (DrawingCommandPlacement2D placement in entry.Content.Placements())
            {
                // Glyph images need no path estimate. Resolve only strokes whose metric
                // space can require a new outline or width under a parent transform.
                DrawingCommand2D command = placement.Command is StrokePathCommand2D { Style.MetricSpace: StrokeMetricSpace2D.ContentParent }
                    ? placement.Resolve() : placement.Command;
                Path2D? path = command switch
                {
                    FillPathCommand2D fill => fill.Path,
                    StrokePathCommand2D stroke => stroke.Path,
                    _ => null,
                };
                if (path is null || path.Segments.Count == 0)
                {
                    continue;
                }

                float padding = command is StrokePathCommand2D outline ? outline.Style.Width * Math.Max(1, outline.Style.MiterLimit) / 2 : 0;
                Rect2D bounds = path.ControlBounds;
                Geometry2D.GetTransformedBoundsBcl(
                    new(bounds.X - padding, bounds.Y - padding),
                    new(bounds.X + bounds.Width + padding, bounds.Y + bounds.Height + padding),
                    (ReferenceEquals(command, placement.Command) ? placement.State.Transform : command.State.Transform) * entry.Transform,
                    out Vector2 lower,
                    out Vector2 upper);
                lower -= Vector2.One;
                upper += Vector2.One;
                yield return new(lower, upper, path.Segments.Count * (command is StrokePathCommand2D ? 2f : 1f));
            }
        }
    }

    private static void Split(ScissorRect region, Work[] work, List<ScissorRect> output, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        bool horizontal = region.Width >= region.Height;
        uint longest = horizontal ? region.Width : region.Height;
        if (longest < MinimumEdge * 2 || Estimate(region, work) <= EdgeBudget)
        {
            output.Add(region);
            return;
        }

        uint half = longest / 2;
        if (horizontal)
        {
            Split(region with { Width = half }, work, output, token);
            Split(region with { X = region.X + half, Width = region.Width - half }, work, output, token);
        }
        else
        {
            Split(region with { Height = half }, work, output, token);
            Split(region with { Y = region.Y + half, Height = region.Height - half }, work, output, token);
        }
    }

    private static double Estimate(ScissorRect region, Work[] work)
    {
        double cost = 0;
        foreach (Work path in work)
        {
            float width = Math.Min(region.X + region.Width, path.Maximum.X) - Math.Max(region.X, path.Minimum.X);
            float height = Math.Min(region.Y + region.Height, path.Maximum.Y) - Math.Max(region.Y, path.Minimum.Y);
            if (width > 0 && height > 0)
            {
                Vector2 size = path.Maximum - path.Minimum;
                cost += (path.Edges * (double)width * height) / (size.X * (double)size.Y);
            }

            if (cost > EdgeBudget)
            {
                break;
            }
        }

        return cost;
    }

    private readonly record struct Work(Vector2 Minimum, Vector2 Maximum, float Edges);
}
