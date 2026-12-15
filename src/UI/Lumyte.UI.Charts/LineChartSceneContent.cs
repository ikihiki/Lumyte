using System.Numerics;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.UI.Charts;

// One instance per adapter, never shared across scenes. Ordinary pans retain all commands.
internal sealed class LineChartSceneContent
{
    private const int ChunkEdges = 256;
    private readonly List<DrawingNodeId2D> _nodes = [];
    private ChartSeries[] _series = [];
    private ChartViewport? _clippedViewport;
    private Vector2 _size;
    private double _scaleX;
    private double _scaleY;
    private double _anchorX;
    private double _anchorY;
    private float _stroke;
    private bool _ready;

    internal void Update(DrawingViewport2D viewport, IReadOnlyList<ChartSeries> series, ChartViewport bounds, Vector2 size, float stroke)
    {
        if (size.X <= 0 || size.Y <= 0)
        {
            return;
        }

        double sx = size.X / (bounds.MaximumX - bounds.MinimumX);
        double sy = size.Y / (bounds.MaximumY - bounds.MinimumY);
        double cx = (bounds.MinimumX - _anchorX) * sx;
        double cy = -(bounds.MaximumY - _anchorY) * sy;
        double limitX = Math.Min(float.MaxValue / 4d, size.X * 1_048_576d);
        double limitY = Math.Min(float.MaxValue / 4d, size.Y * 1_048_576d);
        if (!_ready || _size != size || !_series.SequenceEqual(series) || sx != _scaleX || sy != _scaleY || stroke != _stroke
            || (_clippedViewport is not null && _clippedViewport != bounds) || (_clippedViewport is null && !Supported(cx, cy, limitX, limitY)))
        {
            // Finish CPU preparation before mutating the scene or publishing cache keys.
            List<Chunk>? prepared = Prepare(series, bounds, size, stroke, sx, sy, limitX, limitY);
            bool clipped = prepared is null;
            prepared ??= PrepareClipped(series, bounds, size, stroke);
            _ready = false;
            foreach (DrawingNodeId2D node in _nodes)
            {
                viewport.Remove(node);
            }

            _nodes.Clear();
            viewport.SetCamera(new(0, 0, 1));
            foreach (Chunk chunk in prepared)
            {
                DrawingNodeId2D node = viewport.Insert(_nodes.Count, chunk.Content, chunk.Bounds);
                _nodes.Add(node);
                viewport.SetWorldOffset(node, chunk.Offset);
            }

            _series = series.ToArray();
            _size = size;
            _scaleX = sx;
            _scaleY = sy;
            _stroke = stroke;
            _anchorX = bounds.MinimumX;
            _anchorY = bounds.MaximumY;
            _clippedViewport = clipped ? bounds : null;
            _ready = true;
            cx = cy = 0;
        }

        viewport.SetCamera(_clippedViewport is null ? new(cx, cy, 1) : new(0, 0, 1));
    }

    private static bool Supported(double x, double y, double limitX, double limitY) => double.IsFinite(x) && double.IsFinite(y) && Math.Abs(x) <= limitX && Math.Abs(y) <= limitY;

    // Bound float spacing for both local coordinates and the cancelling visible translation.
    private static bool Precise(double value, float extent)
    {
        float magnitude = (float)(Math.Abs(value) + extent);
        double tolerance = Math.Min(1d / 1024, extent * 1e-5);
        return float.IsFinite(magnitude) && (MathF.BitIncrement(magnitude) - magnitude) <= tolerance;
    }

    private static List<Chunk>? Prepare(IReadOnlyList<ChartSeries> series, ChartViewport bounds, Vector2 size, float stroke, double sx, double sy, double limitX, double limitY)
    {
        var result = new List<Chunk>();
        foreach (ChartSeries item in series)
        {
            for (int start = 0; start < item.Points.Count - 1; start += ChunkEdges)
            {
                int end = Math.Min(start + ChunkEdges, item.Points.Count - 1);
                ChartPoint anchor = item.Points[start];
                double ox = anchor.X;
                double oy = anchor.Y ?? bounds.MaximumY;
                var offset = new DrawingOffset2D((ox - bounds.MinimumX) * sx, -(oy - bounds.MaximumY) * sy);
                if (!Supported(offset.X, offset.Y, limitX, limitY))
                {
                    return null;
                }

                var canvas = new Canvas2D();
                canvas.Begin();
                Vector2 min = new(float.PositiveInfinity);
                Vector2 max = new(float.NegativeInfinity);
                for (int i = start; i < end; i++)
                {
                    ChartPoint a = item.Points[i];
                    ChartPoint b = item.Points[i + 1];
                    if (a.Y is not double ay || b.Y is not double by)
                    {
                        continue;
                    }

                    double ax = (a.X - ox) * sx;
                    double av = -(ay - oy) * sy;
                    double bx = (b.X - ox) * sx;
                    double bv = -(by - oy) * sy;
                    if (!Supported(ax, av, limitX, limitY) || !Supported(bx, bv, limitX, limitY)
                        || !Precise(ax, size.X) || !Precise(bx, size.X) || !Precise(av, size.Y) || !Precise(bv, size.Y))
                    {
                        return null;
                    }

                    Vector2 pa = new((float)ax, (float)av);
                    Vector2 pb = new((float)bx, (float)bv);
                    canvas.DrawLine(pa, pb, item.Color, new StrokeStyle2D { Width = stroke });
                    min = Vector2.Min(min, Vector2.Min(pa, pb));
                    max = Vector2.Max(max, Vector2.Max(pa, pb));
                }

                DrawList2D commands = canvas.End();
                if (commands.Count > 0)
                {
                    result.Add(new(commands, ConservativeBounds(min, max, stroke), offset));
                }
            }
        }

        return result;
    }

    private static List<Chunk> PrepareClipped(IReadOnlyList<ChartSeries> series, ChartViewport bounds, Vector2 size, float stroke)
    {
        var result = new List<Chunk>();
        foreach (ChartSeries item in series)
        {
            var canvas = new Canvas2D();
            canvas.Begin();
            foreach (ChartSegment segment in LineChartGeometry.BuildForDrawing(item, bounds, size, stroke))
            {
                canvas.DrawLine(segment.Start, segment.End, item.Color, new StrokeStyle2D { Width = stroke });
            }

            DrawList2D commands = canvas.End();
            if (commands.Count > 0)
            {
                result.Add(new(commands, ConservativeBounds(Vector2.Zero, size, stroke), new(0, 0)));
            }
        }

        return result;
    }

    private static Rect2D? ConservativeBounds(Vector2 min, Vector2 max, float stroke)
    {
        var bounds = new Rect2D(min.X - stroke, min.Y - stroke, (max.X - min.X) + (2 * stroke), (max.Y - min.Y) + (2 * stroke));
        return float.IsFinite(bounds.X) && float.IsFinite(bounds.Y) && float.IsFinite(bounds.Width) && float.IsFinite(bounds.Height) ? bounds : null;
    }

    private sealed record Chunk(DrawList2D Content, Rect2D? Bounds, DrawingOffset2D Offset);
}
