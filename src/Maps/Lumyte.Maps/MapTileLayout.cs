using System.Numerics;
using Lumyte.Virtualization;

namespace Lumyte.Maps;

/// <summary>Owner-local scratch for admitted requests and the full visible demand, including pending tiles.</summary>
internal sealed class MapTileLayout(VirtualView view)
{
    internal VirtualView View { get; set; } = view;

    internal List<VirtualScrollItem<MapTileId>> Requests { get; } = [];

    internal int VisibleCount { get; set; }

    internal Exception? Error { get; set; }

    internal static double Edge(double zoom, int sourceZoom) => 512 * Math.Pow(2, zoom - sourceZoom);

    // Zoom zero also gives the normalized world coordinates used by the retained drawing adapter.
    internal static VirtualBounds Viewport(MapCamera camera, Vector2 size, int zoom, double margin = 0)
    {
        (double x, double y) = camera.Project();
        int count = 1 << zoom;
        double edge = Edge(camera.Zoom, zoom);
        double width = (size.X + (2 * margin)) / edge;
        double height = (size.Y + (2 * margin)) / edge;
        return new((x * count) - (width / 2), (y * count) - (height / 2), width, height);
    }

    // Choose the nearest world copy for the ring address. Resources and commands retain a normalized key.
    internal static VirtualBounds TileBounds(MapTileId id, VirtualBounds viewport, int zoom)
    {
        int count = 1 << zoom;
        double size = (double)count / (1 << id.Zoom);
        double left = id.X * size;
        double center = viewport.X + (viewport.Width / 2);
        left += count * Math.Round((center - (left + (size / 2))) / count);
        return new(left, id.Y * size, size, size);
    }

    internal static (int First, int Top, int Columns, int Rows) Coverage(VirtualBounds viewport, int zoom)
    {
        if (viewport.Width == 0 || viewport.Height == 0)
        {
            return default;
        }

        int count = 1 << zoom;
        double left = Math.Floor(viewport.X);
        int top = (int)Math.Max(0, Math.Floor(viewport.Y));
        int bottom = (int)Math.Min(count, Math.Ceiling(viewport.Y + viewport.Height));
        int columns = (int)Math.Min(count, Math.Ceiling(viewport.X + viewport.Width) - left);

        // Reduce before integer conversion so arbitrarily wide views visit each source tile only once.
        int first = (int)(((left % count) + count) % count);
        return (first, top, columns, Math.Max(0, bottom - top));
    }
}
