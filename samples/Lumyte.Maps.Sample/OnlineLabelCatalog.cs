using System.Collections.Concurrent;
using System.Diagnostics;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Text.Parley;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Maps.Sample;

// Tile styles supply only font policy. The legacy profile mode can also freeze a global catalog.
internal sealed class OnlineLabelCatalog(ParleyTextEngine2D engine, string family, string schema)
{
    private const int TileLayoutLimit = 16384;
    private readonly object _gate = new();
    private readonly SortedSet<string> _observedLayers = new(StringComparer.Ordinal);
    private readonly HashSet<(string Layer, string Name)> _seen = [];
    private readonly ConcurrentQueue<(string Layer, string Name)> _pending = new();
    private readonly Dictionary<(string Layer, bool Dense), Dictionary<string, TextLayout2D>> _layouts = [];
    private readonly Dictionary<MapDetail, MapStyle> _styles = [];
    private readonly Dictionary<(string FontStyle, string Name), Lazy<TextLayout2D>> _tileLayouts = [];
    private int _hits;
    private int _warmed;
    private long _shapeTicks;
    private int _shapes;
    private MapStyle? _mapLibre;
    private Task<ShapedBatch>? _shaping;
    private int _revision;
    private bool _frozen;

    internal bool UseTileLabels { get; init; }

    internal bool PrepareTileLabelsEarly { get; init; }

    internal string TileLabelStatistics => $"Tile labels: shaped={_shapes}, cacheHits={_hits}, warmed={_warmed}, shapingMs={1000.0 * Interlocked.Read(ref _shapeTicks) / Stopwatch.Frequency:F1}";

    internal int PreparedNames { get; private set; }

    internal double ShapingMilliseconds { get; private set; }

    internal int PendingNames => PrepareTileLabelsEarly ? 0 : _pending.Count + (_shaping is null ? 0 : 1);

    internal string ObservedLayers
    {
        get
        {
            lock (_gate)
            {
                return string.Join(", ", _observedLayers);
            }
        }
    }

    internal void Freeze()
    {
        lock (_gate)
        {
            _frozen = true;
        }
    }

    internal void LoadFrozen(string path)
    {
        CatalogName[] names = JsonSerializer.Deserialize<CatalogName[]>(File.ReadAllBytes(path))
            ?? throw new InvalidDataException("The profile catalog must contain a name array.");
        if (names.Length > 4096 || names.Any(entry => !IsLabelLayer(entry.Layer)
            || string.IsNullOrWhiteSpace(entry.Name) || entry.Name.Length > 64 || entry.Name.Contains('\n')))
        {
            throw new InvalidDataException("The profile catalog contains unsupported names.");
        }

        lock (_gate)
        {
            if (_seen.Count != 0 || _frozen)
            {
                throw new InvalidOperationException("Load a profile catalog before observing tiles.");
            }

            foreach (CatalogName entry in names)
            {
                if (!_seen.Add((entry.Layer, entry.Name)))
                {
                    throw new InvalidDataException("The profile catalog contains duplicate names.");
                }

                _pending.Enqueue((entry.Layer, entry.Name));
            }

            _frozen = true;
        }
    }

    internal void SaveFrozen(string path)
    {
        lock (_gate)
        {
            if (!_frozen)
            {
                throw new InvalidOperationException("Freeze the profile catalog before saving it.");
            }

            CatalogName[] names = _seen.OrderBy(entry => entry.Layer, StringComparer.Ordinal).ThenBy(entry => entry.Name, StringComparer.Ordinal)
                .Select(entry => new CatalogName(entry.Layer, entry.Name)).ToArray();
            File.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(names));
        }
    }

    internal string FrozenFingerprint()
    {
        lock (_gate)
        {
            if (!_frozen)
            {
                throw new InvalidOperationException("Freeze the label catalog before fingerprinting it.");
            }

            byte[] names = JsonSerializer.SerializeToUtf8Bytes(_seen.OrderBy(entry => entry.Layer, StringComparer.Ordinal).ThenBy(entry => entry.Name, StringComparer.Ordinal).Select(entry => new { entry.Layer, entry.Name }));
            return Convert.ToHexString(SHA256.HashData(names));
        }
    }

    internal void Observe(MapTileContent content)
    {
        lock (_gate)
        {
            foreach (MapTileLayer layer in content.Layers)
            {
                if (layer.Features.Length > 0)
                {
                    _observedLayers.Add(layer.Name);
                }

                if (_frozen || (UseTileLabels && !PrepareTileLabelsEarly) || !IsLabelLayer(layer.Name))
                {
                    continue;
                }

                string attributeName = layer.Name == "housenumber" ? "housenumber" : "name";
                foreach (MapTileFeature feature in layer.Features)
                {
                    if (_seen.Count >= (PrepareTileLabelsEarly ? TileLayoutLimit : 4096))
                    {
                        break;
                    }

                    string? name = null;
                    foreach (MapTileAttribute attribute in feature.Attributes)
                    {
                        if (attribute.Name == attributeName)
                        {
                            name = attribute.Value as string;
                            break;
                        }
                    }

                    if (string.IsNullOrWhiteSpace(name) || name.Length > 64 || name.Contains('\n') || !_seen.Add((layer.Name, name)))
                    {
                        continue;
                    }

                    _pending.Enqueue((layer.Name, name));
                }
            }
        }
    }

    internal bool Advance()
    {
        if (_shaping is { IsCompleted: false })
        {
            return false;
        }

        ShapedBatch? batch = _shaping?.GetAwaiter().GetResult();
        _shaping = _pending.IsEmpty ? null : Task.Run(ShapeBatch);
        if (batch is null || batch.Layouts.Count == 0)
        {
            return false;
        }

        foreach (ShapedName entry in batch.Layouts)
        {
            if (!_layouts.TryGetValue((entry.Layer, entry.Dense), out Dictionary<string, TextLayout2D>? layouts))
            {
                _layouts.Add((entry.Layer, entry.Dense), layouts = new(StringComparer.Ordinal));
            }

            layouts.Add(entry.Name, entry.Layout);
        }

        PreparedNames += batch.Layouts.Count / 2;
        ShapingMilliseconds += batch.Milliseconds;
        _revision++;
        _styles.Clear();
        return true;
    }

    internal async ValueTask RetireAsync()
    {
        if (_shaping is not null)
        {
            await _shaping.ConfigureAwait(false);
        }
    }

    internal MapStyle Style(MapDetail detail)
    {
        if (_styles.TryGetValue(detail, out MapStyle? existing))
        {
            return existing;
        }

        MapStyle style = CreateStyle(detail);
        _styles.Add(detail, style);
        return style;
    }

    private static bool IsLabelLayer(string layer) =>
        layer is "place" or "poi" or "transportation_name" or "water_name" or "park" or "aerodrome_label" or "mountain_peak" or "housenumber";

    private static List<MapStyleLayer> GeometryLayers(MapDetail detail)
    {
        var layers = new List<MapStyleLayer>();
        if (detail != MapDetail.Base)
        {
            layers.Add(new("landcover", new(0.83f, 0.89f, 0.78f, 1)));
            layers.Add(new("landuse", new(0.91f, 0.91f, 0.85f, 1)));
            layers.Add(new("park", new(0.77f, 0.87f, 0.70f, 1)));
            layers.Add(new("building", new(0.84f, 0.82f, 0.78f, 1)));
        }

        layers.Add(new("water", new(0.60f, 0.77f, 0.88f, 1)));
        if (detail != MapDetail.Base)
        {
            layers.Add(new("waterway", new(0.54f, 0.72f, 0.84f, 1), new() { Width = 1.3f }));
        }

        layers.Add(new("transportation", new(0.72f, 0.68f, 0.62f, 1), new() { Width = 5 }));
        layers.Add(new("transportation", new(1, 0.99f, 0.94f, 1), new() { Width = 3 }));
        return layers;
    }

    private MapStyle CreateStyle(MapDetail detail)
    {
        MapStyle? imported = detail == MapDetail.MapLibre ? _mapLibre ??= MapLibreStyle.Parse(TokyoStyle.Json, schema, "tokyo-v8", "openmaptiles") : null;
        List<MapStyleLayer> layers = imported?.Layers.ToList() ?? GeometryLayers(detail);
        if (detail is MapDetail.Labels or MapDetail.Dense or MapDetail.MapLibre)
        {
            AddLabelLayers(layers, detail);
        }

        return new(schema, $"openfreemap-{detail}-{(UseTileLabels ? 0 : _revision)}", imported?.Background ?? new(0.95f, 0.94f, 0.90f, 1), layers);
    }

    private void AddLabelLayers(List<MapStyleLayer> layers, MapDetail detail)
    {
        bool dense = detail is MapDetail.Dense or MapDetail.MapLibre;
        MapTileLabelSource? tileLabels = UseTileLabels ? new((layer, name) => TileLayout(layer, name, dense)) : null;
        AddLabels("place", MapLabelPlacement.Point);
        AddLabels("water_name", MapLabelPlacement.Point);
        AddLabels("water_name", MapLabelPlacement.LineCenter);
        AddLabels("park", MapLabelPlacement.Point);
        if (detail == MapDetail.MapLibre)
        {
            AddLabels("park", MapLabelPlacement.PolygonInterior);
            AddLabels("aerodrome_label", MapLabelPlacement.Point);
            AddLabels("mountain_peak", MapLabelPlacement.Point);
            AddLabels("mountain_peak", MapLabelPlacement.LineCenter);
        }

        AddLabels("transportation_name", MapLabelPlacement.Point);
        AddLabels("transportation_name", MapLabelPlacement.AlongLine);
        AddLabels("poi", MapLabelPlacement.Point);
        if (detail == MapDetail.MapLibre)
        {
            AddLabels("housenumber", MapLabelPlacement.Point);
        }

        void AddLabels(string layer, MapLabelPlacement placement)
        {
            Vector2 offset = placement == MapLabelPlacement.Point ? new(4, -7) : default;
            float padding = dense ? 0.5f : 4;
            float repeat = placement == MapLabelPlacement.AlongLine ? (dense ? 150 : 300) : 0;
            string attribute = layer == "housenumber" ? "housenumber" : "name";
            if (tileLabels is not null)
            {
                MapTileLabelSource source = attribute == "name" ? tileLabels : new((key, value) => TileLayout(key, value, dense), attribute);
                layers.Add(MapStyleLayer.Labels(layer, MapLabelStyle.ForTile(source, offset, placement, avoidCollisions: true, collisionPadding: padding, repeatDistance: repeat)));
            }
            else if (_layouts.TryGetValue((layer, dense), out Dictionary<string, TextLayout2D>? layouts))
            {
                layers.Add(MapStyleLayer.Labels(layer, new(layouts, attributeName: attribute, offset: offset, placement: placement, avoidCollisions: true, collisionPadding: padding, repeatDistance: repeat)));
            }
        }
    }

    private ShapedBatch ShapeBatch()
    {
        long started = Stopwatch.GetTimestamp();
        var layouts = new List<ShapedName>();
        int prepared = 0;
        while (prepared < (PrepareTileLabelsEarly ? 512 : 16) && (prepared == 0 || Stopwatch.GetElapsedTime(started).TotalMilliseconds < (PrepareTileLabelsEarly ? 30 : 5)) && _pending.TryDequeue(out (string Layer, string Name) entry))
        {
            if (PrepareTileLabelsEarly)
            {
                _ = TileLayout(entry.Layer, entry.Name, true);
                Interlocked.Increment(ref _warmed);
                prepared++;
                continue;
            }

            foreach (bool dense in new[] { false, true })
            {
                layouts.Add(new(entry.Layer, entry.Name, dense, ShapeName(entry.Layer, entry.Name, dense)));
            }

            prepared++;
        }

        return new(layouts, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
    }

    private TextLayout2D TileLayout(string layer, string name, bool dense)
    {
        if (!PrepareTileLabelsEarly || !dense)
        {
            return ShapeName(layer, name, dense);
        }

        // Dense POI, street and house number labels share the same size, paint and font.
        (string FontStyle, string Name) key = (layer is "place" or "water_name" ? layer : "default", name);
        Lazy<TextLayout2D>? layout;
        lock (_tileLayouts)
        {
            if (_tileLayouts.TryGetValue(key, out layout))
            {
                _hits++;
            }
            else if (_tileLayouts.Count < TileLayoutLimit)
            {
                layout = new(() => Shape());
                _tileLayouts.Add(key, layout);
            }
        }

        // Never hold the catalog lock while entering the font engine.
        return layout?.Value ?? Shape();

        TextLayout2D Shape()
        {
            long start = Stopwatch.GetTimestamp();
            TextLayout2D result = ShapeName(layer, name, true);
            Interlocked.Add(ref _shapeTicks, Stopwatch.GetTimestamp() - start);
            Interlocked.Increment(ref _shapes);
            return result;
        }
    }

    private TextLayout2D ShapeName(string layer, string name, bool dense)
    {
        float size = layer == "place" ? (dense ? 13 : 16) : layer == "water_name" ? (dense ? 11 : 13) : dense ? 10 : 12;
        SRgba<float> color = layer == "water_name" ? new(0.16f, 0.36f, 0.54f, 1) : new(0.22f, 0.24f, 0.27f, 1);
        string singleLine = name.Replace('\r', ' ').Replace('\n', ' ').Replace('\u0085', ' ').Replace('\u2028', ' ').Replace('\u2029', ' ');
        TextLayout2D layout = engine.CreateLayout(singleLine, new() { FontFamily = family, FontSize = size, Locale = "ja-JP", NormalizeForMtsdf = true }, PaintGraph2D.Solid(color));
        return layout.Text == name ? layout : TextLayout2D.FromDrawings(name, layout.Bounds, layout.AdvanceBounds, layout.LineCount, layout.Drawings);
    }

    private sealed record ShapedName(string Layer, string Name, bool Dense, TextLayout2D Layout);

    private sealed record ShapedBatch(List<ShapedName> Layouts, double Milliseconds);

    private sealed record CatalogName(string Layer, string Name);
}
