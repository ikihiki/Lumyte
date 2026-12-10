using System.Numerics;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Maps;

/// <summary>Adapts an owned map's adopted tiles to scene-owned viewports and stable local content.</summary>
/// <remarks>Serialize Update with the map owner. Dispose read leases before updating. Dispose this adapter before its borrowed map and drawing resources.</remarks>
public sealed class MapDrawingScene2D : IDisposable
{
    private readonly MapSession _map;
    private readonly bool _ownsScene;
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="MapDrawingScene2D"/> class.</summary>
    /// <param name="map">Borrowed map session.</param>
    /// <param name="maxCpuBytes">Positive conservative content retention limit.</param>
    public MapDrawingScene2D(MapSession map, long maxCpuBytes = 268435456)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxCpuBytes);
        _map = map;
        MaxCpuBytes = maxCpuBytes;
        Scene = new();
        Node = Scene.Root;
        _ownsScene = true;
    }

    /// <summary>Initializes a new instance of the <see cref="MapDrawingScene2D"/> class inside an existing drawing scene.</summary>
    /// <param name="map">Borrowed map session.</param>
    /// <param name="scene">Borrowed composition scene.</param>
    /// <param name="parent">Parent group outside any viewport.</param>
    /// <param name="index">Insertion index in painter order.</param>
    /// <param name="maxCpuBytes">Positive content retention limit.</param>
    public MapDrawingScene2D(MapSession map, DrawingScene2D scene, DrawingNodeId2D parent, int index, long maxCpuBytes = 268435456)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxCpuBytes);
        _map = map;
        MaxCpuBytes = maxCpuBytes;
        Scene = scene;
        Node = scene.AddGroup(parent, index);
    }

    /// <summary>Gets the adapter-owned scene. Borrow it for the common DrawingRenderer2D and GraphicsPipelineSession.</summary>
    public DrawingScene2D Scene { get; }

    /// <summary>Gets the map's composition group, which can be translated without moving surrounding content.</summary>
    public DrawingNodeId2D Node { get; }

    /// <summary>Gets the positive content retention limit.</summary>
    public long MaxCpuBytes { get; }

    /// <summary>Gets the latest synchronized logical map size.</summary>
    public Vector2 ViewportSize => Size;

    /// <summary>Gets the number of retained tile/style registrations, including invisible content.</summary>
    public int RetainedTiles => Tiles.Count;

    /// <summary>Gets the conservative charge of retained tile commands and paths.</summary>
    public long RetainedCpuBytes { get; internal set; }

    /// <summary>Gets the cumulative tile/style content builds; camera translation does not change content.</summary>
    public long ContentBuilds { get; internal set; }

    /// <summary>Gets the cumulative whole-node evictions.</summary>
    public long Evictions { get; internal set; }

    internal Dictionary<TileKey, Tile> Tiles { get; } = [];

    internal List<DrawingViewport2D> Viewports { get; } = [];

    internal List<DrawingNodeId2D> Overlays { get; } = [];

    internal DrawingNodeId2D? Background { get; set; }

    internal MapStyle? Style { get; set; }

    internal double Zoom { get; set; } = double.NaN;

    internal MapCamera? PublishedCamera { get; set; }

    internal Vector2 Size { get; set; }

    internal ulong? Revision { get; set; }

    internal long Clock { get; set; }

    /// <summary>Synchronizes adopted content and camera without loading tiles or submitting GPU work.</summary>
    public void Update()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Scene.SetClip(Node, null);
        _map.UpdateDrawingScene(this);
    }

    /// <summary>Invalidates CPU registrations and renderer connections; in-flight GPU retirement remains session-owned.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        if (_ownsScene)
        {
            Scene.Dispose();
        }
        else
        {
            Scene.Remove(Node);
        }

        Tiles.Clear();
        Viewports.Clear();
        Overlays.Clear();
        RetainedCpuBytes = 0;
        _disposed = true;
    }

    internal void Remove(TileKey key)
    {
        Tile tile = Tiles[key];
        Viewports[key.Pass].Remove(tile.Node);
        RetainedCpuBytes -= tile.Bytes;
        Tiles.Remove(key);
        Evictions++;
    }

    internal readonly record struct TileKey(int Pass, MapTileId Owner, double Copy);

    internal sealed record Tile(DrawingNodeId2D Node, MapTileContent Source, long Bytes)
    {
        internal long LastUse { get; set; }
    }
}
