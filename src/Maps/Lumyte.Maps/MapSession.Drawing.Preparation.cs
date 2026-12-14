using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;

namespace Lumyte.Maps;

/// <summary>Shares tile preparation helpers with the style-aware recorder.</summary>
public sealed partial class MapSession
{
    private readonly object _labelPreparationIdentity = new();

    private (double X, double Y, double World)? _labelPreparationOrigin;

    private long _drawingPathBytes;

    private static Path2D BuildViewportPath(MapTileFeature feature, uint extent, double left, double top, double size, PathBuilder2D builder, PathOptimizationHints2D hints = PathOptimizationHints2D.PreferLowPreparationCost)
    {
        builder.Clear();
        foreach (MapTilePath path in feature.Paths)
        {
            for (int index = 0; index < path.Points.Length; index++)
            {
                MapPoint point = path.Points[index];
                var position = new Vector2((float)(left + (point.X * size / extent)), (float)(top + (point.Y * size / extent)));
                if (index == 0)
                {
                    builder.MoveTo(position);
                }
                else
                {
                    builder.LineTo(position);
                }
            }

            if (feature.GeometryType == MapGeometryType.Polygon)
            {
                builder.Close();
            }
        }

        return builder.Build(hints);
    }

    private static RecordingCost ComputeRecordingCost(MapTileContent source, MapTileId sourceId, MapStyleLayer paint, double zoom, long remaining, long metadataBudget, int maxLabelCandidates, CancellationToken cancellationToken)
    {
        long metadataBytes = 128;
        List<LabelFeatureCandidate>? features = paint.Label is not null && metadataBudget >= 128 ? [] : null;
        double sourceSize = (512 * Math.Pow(2, zoom)) / (1 << sourceId.Zoom);
        long labelCandidates = 0;
        long perCopy = 256;
        foreach (MapTileLayer layer in source.Layers)
        {
            if (layer.Name != paint.SourceLayer)
            {
                continue;
            }

            foreach (MapTileFeature feature in layer.Features)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!Eligible(feature, paint, zoom, false))
                {
                    continue;
                }

                if (paint.Label is { } labels)
                {
                    if (!labels.TryGet(feature, out TextLayout2D? layout, out long labelCharge))
                    {
                        continue;
                    }

                    long vertices = 0;
                    foreach (MapTilePath path in feature.Paths)
                    {
                        vertices += path.Points.Length;
                    }

                    long candidates = labels.Placement == MapLabelPlacement.Point ? vertices
                        : labels.Placement == MapLabelPlacement.PolygonInterior ? 1 : feature.Paths.Length;
                    if (labels.RepeatDistance > 0)
                    {
                        double repeats = 0;
                        foreach (MapTilePath path in feature.Paths)
                        {
                            repeats += 1 + Math.Ceiling(SourceLineLength(path, sourceSize, layer.Extent) / labels.RepeatDistance);
                        }

                        if (!double.IsFinite(repeats) || repeats > maxLabelCandidates)
                        {
                            throw new InvalidOperationException("Map repeated-label candidate reservation exceeded before recording.");
                        }

                        candidates = (long)repeats;
                    }

                    labelCandidates = checked(labelCandidates + candidates);
                    if (labelCandidates > maxLabelCandidates)
                    {
                        throw new InvalidOperationException("Map label candidate reservation exceeded before recording.");
                    }

                    perCopy = checked(perCopy + (labelCharge * candidates) + (vertices * 128));
                    if (perCopy > remaining)
                    {
                        throw new InvalidOperationException("Map recording CPU reservation exceeded before allocating label plans.");
                    }

                    AddLabelCandidate(ref features, ref metadataBytes, metadataBudget, feature, layer.Extent, layout!, labels, sourceSize);
                    continue;
                }

                long charge = 1024;
                if (paint.Dash is { } dash)
                {
                    double size = (512 * Math.Pow(2, zoom)) / (1 << sourceId.Zoom);
                    double fragments = 0;
                    foreach (MapTilePath path in feature.Paths)
                    {
                        int segments = feature.GeometryType == MapGeometryType.Polygon ? path.Points.Length : path.Points.Length - 1;
                        for (int i = 0; i < segments; i++)
                        {
                            MapPoint a = path.Points[i];
                            MapPoint b = path.Points[(i + 1) % path.Points.Length];
                            double dx = (double)b.X - a.X;
                            double dy = (double)b.Y - a.Y;
                            fragments += 2 + (Math.Sqrt((dx * dx) + (dy * dy)) * size / layer.Extent / dash.Minimum);
                        }
                    }

                    if (!double.IsFinite(fragments) || fragments > remaining / 1024)
                    {
                        throw new InvalidOperationException("Map dash conversion exceeds its CPU recording reservation.");
                    }

                    charge = checked(charge + ((long)Math.Ceiling(fragments) * 1024));
                }

                foreach (MapTilePath path in feature.Paths)
                {
                    charge = checked(charge + 256 + ((paint.PointRadius is null ? 192L : 2048L) * (path.Points.Length + 1)));
                }

                perCopy = checked(perCopy + charge);
            }
        }

        if (perCopy > remaining)
        {
            throw new InvalidOperationException("Map recording CPU reservation exceeded before allocating paths.");
        }

        return new(zoom, perCopy, labelCandidates, features?.ToArray(), metadataBytes);
    }

    private static bool Eligible(MapTileFeature feature, MapStyleLayer paint, double zoom, bool checkLayout = true)
        => (paint.Rule is null || paint.Rule.Matches(feature, zoom)) && (paint.Label is not null
            ? (paint.Label.Placement == MapLabelPlacement.Point ? feature.GeometryType == MapGeometryType.Point
                : paint.Label.Placement == MapLabelPlacement.PolygonInterior ? feature.GeometryType == MapGeometryType.Polygon
                : feature.GeometryType == MapGeometryType.LineString) && (!checkLayout || paint.Label.TryGet(feature, out _, out _))
            : paint.PointRadius is not null
            ? feature.GeometryType == MapGeometryType.Point
            : paint.Stroke is null ? feature.GeometryType == MapGeometryType.Polygon
            : feature.GeometryType == MapGeometryType.LineString || (feature.GeometryType == MapGeometryType.Polygon && paint.Rule?.GeometryType == MapGeometryType.Polygon));

    private void ClearDrawingPaths(Entry entry)
    {
        _drawingPathBytes -= entry.DrawingPathBytes;
        entry.DrawingPathBytes = 0;
        entry.DrawingPaths.Clear();
    }

    private RecordingCost ComputeRecordingCost(Entry entry, MapStyleLayer paint, long remaining, long metadataBudget)
        => ComputeRecordingCost(entry.Lease!.Value, entry.Id, paint, Camera.Zoom, remaining, metadataBudget, _options.MaxLabelCandidates, default);

    private void ClearRecordingCosts(Entry entry)
    {
        long bytes = 0;
        foreach (RecordingCost cost in entry.RecordingCosts.Values)
        {
            bytes += cost.MetadataBytes;
        }

        _recordingPlanBytes -= bytes;
        entry.RecordingCosts.Clear();
        _drawingCpuBytes = _drawingMemory.EstimatedCpuBytes + _drawingContainerBytes + _recordingPlanBytes;
    }

    private Path2D BuildPath(Entry entry, MapTileFeature feature, uint extent, double size, PathBuilder2D builder)
    {
        if (entry.DrawingPathSize != size)
        {
            ClearDrawingPaths(entry);
            entry.DrawingPathSize = size;
        }

        if (entry.DrawingPaths.TryGetValue(feature, out (uint Extent, Path2D Path) cached) && cached.Extent == extent)
        {
            return cached.Path;
        }

        Path2D result = BuildViewportPath(feature, extent, 0, 0, size, builder, PathOptimizationHints2D.ReuseGeometry | PathOptimizationHints2D.PreferLowPreparationCost);
        long bytes = checked(256L + ((long)result.Segments.Count * 32));
        long budget = Math.Min(16 * 1024 * 1024, _options.MaxRecordingCpuBytes / 4);
        if (!entry.DrawingPaths.ContainsKey(feature) && bytes <= budget - _drawingPathBytes)
        {
            entry.DrawingPaths.Add(feature, (extent, result));
            entry.DrawingPathBytes += bytes;
            _drawingPathBytes += bytes;
        }

        return result;
    }

    private bool Eligible(MapTileFeature feature, MapStyleLayer paint, bool checkLayout = true)
        => Eligible(feature, paint, Camera.Zoom, checkLayout);

    private readonly record struct RecordingCost(double Zoom, long Bytes, long Candidates, LabelFeatureCandidate[]? Features, long MetadataBytes);

    private readonly record struct LabelPreparationLayerKey(object Scope, MapStyle Style);
}
