using System.Numerics;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.UI.Charts;

internal sealed class ScatterPlotSceneContent
{
    private readonly List<DrawingNodeId2D> _nodes = [];
    private ChartSeries[] _series = [];
    private ChartViewport? _bounds;
    private Vector2 _size;
    private float _diameter;

    internal static void Record(DrawingCanvas2D canvas, IReadOnlyList<ChartSeries> series, ChartViewport bounds, Vector2 size, float diameter)
    {
        float radius = diameter / 2;
        foreach (ChartSeries item in series)
        {
            foreach (ChartPoint point in item.Points)
            {
                if (point.Y is not { } y)
                {
                    continue;
                }

                double px = ((point.X - bounds.MinimumX) / (bounds.MaximumX - bounds.MinimumX)) * size.X;
                double py = (1 - ((y - bounds.MinimumY) / (bounds.MaximumY - bounds.MinimumY))) * size.Y;
                if (double.IsFinite(px) && double.IsFinite(py) && px >= -radius && px <= size.X + radius && py >= -radius && py <= size.Y + radius)
                {
                    canvas.FillCircle(new((float)px, (float)py), radius, item.Color);
                }
            }
        }
    }

    internal void Update(DrawingViewport2D viewport, IReadOnlyList<ChartSeries> series, ChartViewport bounds, Vector2 size, float diameter)
    {
        if (_bounds == bounds && _size == size && _diameter == diameter && _series.SequenceEqual(series))
        {
            return;
        }

        var chunks = new List<DrawList2D>();
        if (size.X > 0 && size.Y > 0)
        {
            foreach (ChartSeries item in series)
            {
                for (int offset = 0; offset < item.Points.Count; offset += 256)
                {
                    var canvas = new Canvas2D();
                    canvas.Begin();
                    Record(canvas, new[] { new ChartSeries(item.Key, item.Name, item.Points.Skip(offset).Take(256), item.Color) }, bounds, size, diameter);
                    DrawList2D drawing = canvas.End();
                    if (drawing.Count > 0)
                    {
                        chunks.Add(drawing);
                    }
                }
            }
        }

        foreach (DrawingNodeId2D node in _nodes)
        {
            viewport.Remove(node);
        }

        _nodes.Clear();
        viewport.SetCamera(new(0, 0, 1));
        foreach (DrawList2D drawing in chunks)
        {
            _nodes.Add(viewport.Insert(_nodes.Count, drawing, new(0, 0, size.X, size.Y)));
        }

        _bounds = bounds;
        _size = size;
        _diameter = diameter;
        _series = series.ToArray();
    }
}
