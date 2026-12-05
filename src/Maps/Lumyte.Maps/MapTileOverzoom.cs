using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Lumyte.Maps;

/// <summary>Bounded immutable ancestor geometry projection into a descendant tile, outside recording.</summary>
public static class MapTileOverzoom
{
    /// <summary>Projects buffered geometry without clipping rings, reordering features or changing attributes.</summary>
    /// <param name="content">Already decoded ancestor content.</param>
    /// <param name="ancestor">Source XYZ identity.</param>
    /// <param name="descendant">Same or descendant XYZ identity, at most8 levels deeper.</param>
    /// <param name="profile">Aggregate output, peak, feature and vertex limits.</param>
    /// <param name="cancellationToken">Stop signal checked before allocation and between features.</param>
    /// <returns>Independent immutable geometry sharing immutable attribute values.</returns>
    public static MapTileContent Project(MapTileContent content, MapTileId ancestor, MapTileId descendant, MapTileLoadProfile profile, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(profile);
        cancellationToken.ThrowIfCancellationRequested();
        ancestor = ancestor.Normalize();
        descendant = descendant.Normalize();
        int delta = descendant.Zoom - ancestor.Zoom;
        if (delta is < 0 or > 8 || (descendant.X >> delta) != ancestor.X || (descendant.Y >> delta) != ancestor.Y)
        {
            throw new ArgumentException("Target must descend from source by at most8 zoom levels.");
        }

        if (content.SourceRevision.Length is 0 or > 256 || content.RetainedBytes < 0 || content.PeakBuildBytes < content.RetainedBytes || content.Layers.Length > 4096)
        {
            throw new ArgumentException("Invalid bounded ancestor content.");
        }

        int scale = 1 << delta;
        int offsetX = descendant.X - (ancestor.X * scale);
        int offsetY = descendant.Y - (ancestor.Y * scale);
        long extra = 1024;
        long features = 0;
        long vertices = 0;
        foreach (MapTileLayer layer in content.Layers)
        {
            if (layer.Extent == 0)
            {
                throw new ArgumentException("Positive source layer extent is required.");
            }

            extra = checked(extra + 128);
            foreach (MapTileFeature feature in layer.Features)
            {
                cancellationToken.ThrowIfCancellationRequested();
                features++;
                extra = checked(extra + 256);
                foreach (MapTilePath path in feature.Paths)
                {
                    extra = checked(extra + 128 + (8L * path.Points.Length));
                    vertices += path.Points.Length;
                    if (features > profile.MaxFeatures || vertices > profile.MaxVertices || extra > profile.MaxDecodedBytes)
                    {
                        throw new InvalidOperationException("Overzoom geometry capacity exceeded.");
                    }

                    foreach (MapPoint point in path.Points)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        _ = ConvertPoint(point, layer.Extent, scale, offsetX, offsetY);
                    }
                }

                if (features > profile.MaxFeatures || vertices > profile.MaxVertices || extra > profile.MaxDecodedBytes)
                {
                    throw new InvalidOperationException("Overzoom geometry capacity exceeded.");
                }
            }
        }

        long retained = checked(content.RetainedBytes + extra);
        long peak = checked(content.PeakBuildBytes + extra + 4096);
        if (retained > profile.MaxDecodedBytes || peak > profile.MaxReservationBytesPerTile)
        {
            throw new InvalidOperationException("Overzoom aggregate resource budget exceeded.");
        }

        ImmutableArray<MapTileLayer>.Builder layers = ImmutableArray.CreateBuilder<MapTileLayer>(content.Layers.Length);
        foreach (MapTileLayer layer in content.Layers)
        {
            ImmutableArray<MapTileFeature>.Builder projected = ImmutableArray.CreateBuilder<MapTileFeature>(layer.Features.Length);
            foreach (MapTileFeature feature in layer.Features)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ImmutableArray<MapTilePath>.Builder paths = ImmutableArray.CreateBuilder<MapTilePath>(feature.Paths.Length);
                foreach (MapTilePath path in feature.Paths)
                {
                    ImmutableArray<MapPoint>.Builder points = ImmutableArray.CreateBuilder<MapPoint>(path.Points.Length);
                    foreach (MapPoint point in path.Points)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        points.Add(ConvertPoint(point, layer.Extent, scale, offsetX, offsetY));
                    }

                    paths.Add(path with { Points = points.MoveToImmutable() });
                }

                projected.Add(feature with { Paths = paths.MoveToImmutable() });
            }

            layers.Add(layer with { Features = projected.MoveToImmutable() });
        }

        cancellationToken.ThrowIfCancellationRequested();
        string identity = string.Create(CultureInfo.InvariantCulture, $"overzoom-v1|{content.SourceRevision}|{ancestor.Zoom}/{ancestor.X}/{ancestor.Y}|{descendant.Zoom}/{descendant.X}/{descendant.Y}");
        string revision = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
        return new(layers.MoveToImmutable(), revision, retained, peak);
    }

    private static MapPoint ConvertPoint(MapPoint point, uint extent, int scale, int offsetX, int offsetY)
    {
        long x = ((long)point.X * scale) - ((long)offsetX * extent);
        long y = ((long)point.Y * scale) - ((long)offsetY * extent);
        if (x is < int.MinValue or > int.MaxValue || y is < int.MinValue or > int.MaxValue)
        {
            throw new InvalidOperationException("Overzoom geometry exceeds signed coordinate capacity.");
        }

        return new((int)x, (int)y);
    }
}
