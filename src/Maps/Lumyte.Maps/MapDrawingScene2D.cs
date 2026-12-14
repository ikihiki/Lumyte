using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;

namespace Lumyte.Maps;

/// <summary>Adapts an owned map's adopted tiles to scene-owned viewports and stable local content.</summary>
/// <remarks>Serialize Update with the map owner. Dispose read leases before updating. Dispose this adapter before its borrowed map and drawing resources.</remarks>
public sealed class MapDrawingScene2D : IDisposable
{
    private readonly MapSession _map;
    private readonly bool _ownsScene;
    private bool _disposed;
    private TextDrawingContext2D? _publishedText;
    private float _publishedTextScale;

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
    public Vector2 ViewportSize => RequestedSize;

    /// <summary>Gets or sets the borrowed text asset owner; null preserves vector text recording.</summary>
    /// <remarks>The owner advances text preparation between updates. The map only publishes completed recordings.</remarks>
    public TextDrawingContext2D? TextContext { get; set; }

    /// <summary>Gets or sets the finite positive logical-to-physical label scale.</summary>
    public float TextPhysicalScale { get; set; } = 1;

    /// <summary>Gets or sets a value indicating whether a new viewport requires all its visible tiles and text before publication.</summary>
    /// <remarks>Enable before the first update. The owner can use the completed scene to prepare renderer resources before presenting it.</remarks>
    public bool RequireCompleteViewport { get; set; }

    /// <summary>Gets the currently retained label node identities for diagnostics.</summary>
    public IReadOnlyCollection<DrawingNodeId2D> LabelNodes => Labels.Values.Select(label => label.Node).ToArray();

    /// <summary>Gets the number of retained tile/style registrations, including invisible content.</summary>
    public int RetainedTiles => Tiles.Count;

    /// <summary>Gets the conservative charge of retained tile commands, labels, overlays and placement metadata.</summary>
    public long RetainedCpuBytes { get; internal set; }

    /// <summary>Gets the cumulative tile/style content builds; camera translation does not change content.</summary>
    public long ContentBuilds { get; internal set; }

    /// <summary>Gets the cumulative label content builds, excluding placement-only updates.</summary>
    public long LabelContentBuilds { get; internal set; }

    /// <summary>Gets the number of retained labels, including currently hidden labels.</summary>
    public int RetainedLabels => Labels.Count;

    /// <summary>Gets the number of pans whose unchanged candidate membership reused label placement.</summary>
    public long LabelPlacementReuses { get; internal set; }

    /// <summary>Gets or sets a value indicating whether translation-invariant label placement may be reused.</summary>
    /// <remarks>Disable between serialized updates to compare with full collision placement.</remarks>
    public bool ReuseLabelPlacements { get; set; } = true;

    /// <summary>Gets the cumulative whole-node evictions.</summary>
    public long Evictions { get; internal set; }

    /// <summary>Gets visible labels waiting for complete text assets.</summary>
    public int PendingTextLabels => RequireCompleteViewport ? PendingViewportTextLabels : Labels.Values.Count(label => label.Visible && label.PendingText is not null);

    /// <summary>Gets a value indicating whether the latest CPU viewport has been published. Progressive mode can still have text placeholders.</summary>
    public bool IsMapPresentationReady => Revision == _map.DisplayRevision;

    /// <summary>Gets the number of pending CPU scene preparations, including a required refresh (zero or one).</summary>
    public int PendingMapPreparations { get; internal set; }

    /// <summary>Gets the number of completed background analysis plans, including superseded plans.</summary>
    public long MapPreparationBuilds { get; internal set; }

    /// <summary>Gets the CPU duration of the last completed background analysis, excluding queue time.</summary>
    public double MapPreparationMilliseconds { get; internal set; }

    /// <summary>Gets the latest preparation failure; a changed display demand permits a retry.</summary>
    public Exception? MapPreparationError { get; internal set; }

    /// <summary>Gets the conservative retained analysis charge, including shared command references.</summary>
    public long MapPreparationRetainedBytes { get; internal set; }

    /// <summary>Gets the bounded CPU reservation for the outstanding preparation.</summary>
    public long MapPreparationReservedBytes { get; internal set; }

    internal bool PublishedTextConfigurationMatches => ReferenceEquals(_publishedText, TextContext) && _publishedTextScale == TextPhysicalScale;

    internal int PendingViewportTextLabels { get; set; }

    internal long ContentBudget => MaxCpuBytes - MapPreparationRetainedBytes - MapPreparationReservedBytes;

    internal Dictionary<TileKey, Tile> Tiles { get; } = [];

    internal List<DrawingViewport2D> Viewports { get; } = [];

    internal List<DrawingNodeId2D> Overlays { get; } = [];

    internal Dictionary<int, long> OverlayBytes { get; } = [];

    internal Dictionary<int, DrawingViewport2D> LabelViewports { get; } = [];

    internal Dictionary<LabelKey, Label> Labels { get; } = [];

    internal LabelPanCache? PanCache { get; set; }

    internal DrawingNodeId2D? Background { get; set; }

    internal MapStyle? Style { get; set; }

    internal double Zoom { get; set; } = double.NaN;

    internal MapCamera? PublishedCamera { get; set; }

    internal Vector2 RequestedSize { get; set; }

    internal Vector2 Size { get; set; }

    internal ulong? Revision { get; set; }

    internal long Clock { get; set; }

    /// <summary>Publishes completed CPU analysis and schedules the latest demand without blocking on preparation or submitting GPU work.</summary>
    public void Update()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Scene.SetClip(Node, null);
        if (RequireCompleteViewport && !PublishedTextConfigurationMatches)
        {
            Revision = null;
        }

        _map.UpdateDrawingScene(this);
        if (RequireCompleteViewport)
        {
            if (IsMapPresentationReady)
            {
                _publishedText = TextContext;
                _publishedTextScale = TextPhysicalScale;
            }

            return;
        }

        if (TextContext is { } text)
        {
            foreach ((LabelKey key, Label label) in Labels)
            {
                if (!label.Visible || label.Run is null || label.Style is not MapLabelStyle style)
                {
                    continue;
                }

                if (label.PendingText is null && ReferenceEquals(label.TextOwner, text) && label.TextScale == TextPhysicalScale)
                {
                    continue;
                }

                var effect = new GlyphRunStyle2D { HaloWidth = style.HaloWidth, HaloColor = style.HaloColor };
                if (text.TryGetDrawing(label.Run, out DrawList2D? content, TextPhysicalScale, effect))
                {
                    bool changed = label.PendingText is not null || !ReferenceEquals(content, label.TextDrawing);
                    if (label.PendingText is { } pending)
                    {
                        pending.TrySetResult(content);
                        label.PendingText = null;
                    }
                    else if (!ReferenceEquals(content, label.TextDrawing))
                    {
                        LabelViewports[key.Pass].ReplaceContent(label.Node, content, label.Bounds);
                    }

                    label.TextDrawing = content;
                    label.TextOwner = text;
                    label.TextScale = TextPhysicalScale;
                    if (changed)
                    {
                        LabelContentBuilds++;
                    }
                }
                else
                {
                    text.Prepare(label.Run, TextPhysicalScale, effect);
                    if (label.PendingText is null)
                    {
                        label.PendingText = new(TaskCreationOptions.RunContinuationsAsynchronously);
                        LabelViewports[key.Pass].QueueContent(label.Node, label.PendingText.Task, label.Bounds);
                    }
                }
            }

            foreach (DrawingViewport2D viewport in LabelViewports.Values)
            {
                viewport.PublishPreparedContent();
            }
        }
    }

    /// <summary>Invalidates CPU registrations and renderer connections; in-flight GPU retirement remains session-owned.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _map.ReleaseDrawingScene(this);
        PendingMapPreparations = 0;
        MapPreparationRetainedBytes = MapPreparationReservedBytes = 0;
        if (_ownsScene)
        {
            Scene.Dispose();
        }
        else
        {
            Scene.Remove(Node);
        }

        foreach (Label label in Labels.Values)
        {
            label.PendingText?.TrySetCanceled();
        }

        Tiles.Clear();
        Viewports.Clear();
        Overlays.Clear();
        OverlayBytes.Clear();
        Labels.Clear();
        PanCache = null;
        LabelViewports.Clear();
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

    internal void RemoveLabel(LabelKey key)
    {
        Label label = Labels[key];
        label.PendingText?.TrySetCanceled();
        LabelViewports[key.Pass].Remove(label.Node);
        RetainedCpuBytes -= label.Bytes;
        Labels.Remove(key);
        Evictions++;
    }

    internal void ClearPanCache()
    {
        RetainedCpuBytes -= PanCache?.Bytes ?? 0;
        PanCache = null;
    }

    internal readonly record struct TileKey(int Pass, MapTileId Owner, double Copy);

    internal readonly record struct LabelKey(int Pass, MapTileContent Source, MapTileId Owner, double Copy, int Ordinal);

    internal readonly record struct LabelPlanKey(int Pass, MapTileContent Source, MapTileId Owner, double Copy);

    internal sealed record LabelPanCache(Vector2 Size, double Zoom, double X, double Y, double MarginX, double MarginY, LabelPlanKey[] Plans, Dictionary<LabelKey, DrawingOffset2D> Origins, long Bytes);

    internal sealed record Label(DrawingNodeId2D Node, object Layout, object Style, Matrix3x2[]? Placements, long Bytes)
    {
        internal bool Visible { get; set; }

        internal Rect2D Bounds { get; init; }

        internal DrawList2D? TextDrawing { get; set; }

        internal TaskCompletionSource<DrawList2D>? PendingText { get; set; }

        internal TextDrawingContext2D? TextOwner { get; set; }

        internal float TextScale { get; set; }

        internal GlyphRun2D? Run { get; init; }

        internal long LastUse { get; set; }

        internal DrawingOffset2D Origin { get; set; }
    }

    internal sealed record Tile(DrawingNodeId2D Node, MapTileContent Source, DrawList2D Content, long Bytes)
    {
        internal long LastUse { get; set; }
    }
}
