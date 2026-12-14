using System.Numerics;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.UI.Charts;

// One instance per adapter, never shared across scenes. Camera-only pans retain all commands.
internal sealed class LineChartSceneContent
{
    private const int ChunkEdges = 256;
    private readonly List<DrawingNodeId2D> _nodes = [];
    private ChartSeries[] _series = [];
    private double _scaleX;
    private double _scaleY;
    private double _anchorX;
    private double _anchorY;
    private float _stroke;

    internal void Update(DrawingViewport2D viewport, IReadOnlyList<ChartSeries> series, ChartViewport bounds, Vector2 size, float stroke)
    {
        if (size.X <= 0 || size.Y <= 0)
        {
            return;
        }

        double sx = size.X / (bounds.MaximumX - bounds.MinimumX);
        double sy = size.Y / (bounds.MaximumY - bounds.MinimumY);
        if (!_series.SequenceEqual(series) || sx != _scaleX || sy != _scaleY || stroke != _stroke)
        {
            foreach (DrawingNodeId2D node in _nodes)
            {
                viewport.Remove(node);
            }

            _nodes.Clear();
            _series = series.ToArray();
            _scaleX = sx;
            _scaleY = sy;
            _stroke = stroke;
            _anchorX = bounds.MinimumX;
            _anchorY = bounds.MaximumY;
            foreach (ChartSeries item in series)
            {
                for (int start = 0; start < item.Points.Count - 1; start += ChunkEdges)
                {
                    int end = Math.Min(start + ChunkEdges, item.Points.Count - 1);
                    ChartPoint anchor = item.Points[start];
                    double ox = anchor.X;
                    double oy = anchor.Y ?? _anchorY;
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

                        Vector2 pa = Project(a.X, ay);
                        Vector2 pb = Project(b.X, by);
                        canvas.DrawLine(pa, pb, item.Color, new StrokeStyle2D { Width = stroke });
                        min = Vector2.Min(min, Vector2.Min(pa, pb));
                        max = Vector2.Max(max, Vector2.Max(pa, pb));
                    }

                    DrawList2D commands = canvas.End();
                    if (!float.IsFinite(min.X))
                    {
                        continue;
                    }

                    // Include the complete stroke so edge-touching chunks cannot be culled.
                    float pad = stroke;
                    DrawingNodeId2D node = viewport.Insert(_nodes.Count, commands, new(min.X - pad, min.Y - pad, max.X - min.X + (2 * pad), max.Y - min.Y + (2 * pad)));
                    viewport.SetWorldOffset(node, new((ox - _anchorX) * sx, -(oy - _anchorY) * sy));
                    _nodes.Add(node);

                    Vector2 Project(double x, double y)
                    {
                        var result = new Vector2((float)((x - ox) * sx), (float)(-(y - oy) * sy));
                        if (!float.IsFinite(result.X) || !float.IsFinite(result.Y))
                        {
                            throw new ArgumentOutOfRangeException(nameof(series), "Chart chunk exceeds finite scene coordinates.");
                        }

                        return result;
                    }
                }
            }
        }

        viewport.SetCamera(new((bounds.MinimumX - _anchorX) * sx, -(bounds.MaximumY - _anchorY) * sy, 1));
    }
}
