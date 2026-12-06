using System.Numerics;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Maps;

/// <summary>Stable sort-key priority across all source tiles and visible world copies in one symbol pass.</summary>
public sealed partial class MapSession
{
    private void RecordSortedSymbols(DrawingCanvas2D canvas, MapStyleLayer paint, List<DrawItem> items, List<LabelBox> accepted)
    {
        var tasks = new List<SymbolTask>();
        foreach (DrawItem item in items)
        {
            if (!TryPlacement(item, paint, out Placement placement, out int copies))
            {
                continue;
            }

            for (int copy = 0; copy < copies; copy++)
            {
                foreach (MapTileLayer layer in item.Entry.Lease!.Value.Layers)
                {
                    if (layer.Name != paint.SourceLayer)
                    {
                        continue;
                    }

                    foreach (MapTileFeature feature in layer.Features)
                    {
                        if (!Eligible(feature, paint))
                        {
                            continue;
                        }

                        if (tasks.Count == 65536)
                        {
                            throw new InvalidOperationException("Global symbol sorting exceeds its preflight feature-copy capacity.");
                        }

                        tasks.Add(new(item, placement, copy, layer, feature, paint.Rule!.ResolveSortKey(feature, Camera.Zoom), tasks.Count));
                    }
                }
            }
        }

        tasks.Sort((a, b) =>
        {
            int key = a.Key.CompareTo(b.Key);
            return key != 0 ? key : a.Index.CompareTo(b.Index);
        });
        (double cameraX, double cameraY) = Camera.Project();
        foreach (SymbolTask task in tasks)
        {
            LabelBox? tileBounds = null;
            if (paint.Rule!.ResolveAvoidSymbolEdges(Camera.Zoom))
            {
                Vector2 first = ProjectSourceAnchor(0, 0, task.Layer.Extent, task.Item, task.Placement, task.Copy, cameraX, cameraY);
                Vector2 last = ProjectSourceAnchor(task.Layer.Extent, task.Layer.Extent, task.Layer.Extent, task.Item, task.Placement, task.Copy, cameraX, cameraY);
                tileBounds = new(first.X, first.Y, last.X, last.Y);
            }

            RecordLabelFeature(canvas, paint, task.Item, task.Placement, task.Copy, cameraX, cameraY, accepted, task.Layer, task.Feature, tileBounds);
        }
    }

    private readonly record struct SymbolTask(DrawItem Item, Placement Placement, int Copy, MapTileLayer Layer, MapTileFeature Feature, double Key, int Index);
}
