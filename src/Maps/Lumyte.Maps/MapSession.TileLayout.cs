using Lumyte.Virtualization;

namespace Lumyte.Maps;

/// <summary>Projects the session's admitted source demand into tile-local drawing requests.</summary>
public sealed partial class MapSession
{
    private Comparison<VirtualScrollItem<MapTileId>>? _compareRequests;

    internal MapTileLayout GetTileLayout(VirtualScrollRanges ranges, MapTileLayout? reuse = null, bool includePrefetch = true)
    {
        EnsureAvailable();
        int zoom = TileDrawingZoom;
        VirtualBounds boundsInTiles = MapTileLayout.Viewport(Camera, _viewport, zoom);
        if (reuse?.View.Visible is { } last)
        {
            // Keep absolute ring addresses continuous when longitude wraps across the date line.
            int world = 1 << zoom;
            double delta = last.X + (last.Width / 2) - (boundsInTiles.X + (boundsInTiles.Width / 2));
            boundsInTiles = boundsInTiles with { X = boundsInTiles.X + (world * Math.Round(delta / world)) };
        }

        VirtualView view = ranges.CreateView(boundsInTiles);
        MapTileLayout layout = reuse ?? new(view);
        layout.View = view;
        layout.Requests.Clear();
        layout.VisibleCount = 0;
        layout.Error = null;
        if (_stopping || _viewport.X == 0 || _viewport.Y == 0)
        {
            return layout;
        }

        if (_spatial)
        {
            // Count all visible addresses even when metadata slots are waiting for retirement.
            (_, _, int columns, int rows) = MapTileLayout.Coverage(view.Visible, zoom);
            if ((long)columns * rows > _options.MaxPendingTiles)
            {
                layout.Error = new InvalidOperationException("Visible tile demand exceeds MaxPendingTiles.");
                return layout;
            }

            layout.VisibleCount = columns * rows;
        }

        foreach (Entry entry in _entries)
        {
            MapTileId id = entry.Id;
            if (id.Zoom != zoom || (_spatial && !IsCurrent(entry)))
            {
                continue;
            }

            VirtualBounds bounds = MapTileLayout.TileBounds(id, view.Visible, zoom);
            if (bounds.Intersects(view.Visible))
            {
                if (!_spatial)
                {
                    layout.VisibleCount++;
                }

                layout.Error ??= entry.Error;
            }
            else if (!includePrefetch || !_virtualPrefetch.Contains(id) || !bounds.Intersects(view.Preload))
            {
                continue;
            }

            // Reading an adopted lease's revision is enough here. Only admitted builds acquire a pin.
            if (!entry.Retiring && entry.Lease is { } lease)
            {
                long column = (long)bounds.X;
                long revision = unchecked((long)lease.Revision);
                if (entry.DrawingRequest is not { } item || item.Revision != revision || item.Bounds != bounds)
                {
                    long order = ((long)id.Y * (1 << zoom)) + column;
                    entry.DrawingRequest = item = new(id, revision, bounds, order);
                }

                layout.Requests.Add(new(item, column, id.Y));
            }
        }

        layout.Requests.Sort(_compareRequests ??= CompareRequestDistance);
        return layout;
    }

    private int CompareRequestDistance(VirtualScrollItem<MapTileId> left, VirtualScrollItem<MapTileId> right)
    {
        int order = DistanceToCamera(left.Item.Key).CompareTo(DistanceToCamera(right.Item.Key));
        return order != 0 ? order : CompareIds(left.Item.Key, right.Item.Key);
    }
}
