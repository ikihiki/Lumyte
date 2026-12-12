using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Text.Parley;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Maps.Sample;

// Observe runs on resource workers; shaping and immutable style publication
// run on the UI owner, outside Map.Record and its borrowed resource lifetime.
internal sealed class OnlineLabelCatalog(ParleyTextEngine2D engine, string family, string schema)
{
    private readonly object _gate = new();
    private readonly HashSet<(string Layer, string Name)> _seen = [];
    private readonly ConcurrentQueue<(string Layer, string Name)> _pending = new();
    private readonly Dictionary<(string Layer, bool Dense), Dictionary<string, TextLayout2D>> _layouts = [];
    private readonly Dictionary<MapDetail, MapStyle> _styles = [];
    private int _revision;
    private bool _frozen;

    internal int PreparedNames { get; private set; }

    internal double ShapingMilliseconds { get; private set; }

    internal int PendingNames => _pending.Count;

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
        if (names.Length > 4096 || names.Any(entry => entry.Layer is not ("place" or "poi" or "transportation_name" or "water_name" or "park")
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
            if (_frozen)
            {
                return;
            }

            foreach (MapTileLayer layer in content.Layers)
            {
                if (layer.Name is not ("place" or "poi" or "transportation_name" or "water_name" or "park"))
                {
                    continue;
                }

                foreach (MapTileFeature feature in layer.Features)
                {
                    string? name = feature.Attributes.FirstOrDefault(attribute => attribute.Name == "name").Value as string;
                    if (string.IsNullOrWhiteSpace(name) || name.Length > 64 || name.Contains('\n') || _seen.Count >= 4096 || !_seen.Add((layer.Name, name)))
                    {
                        continue;
                    }

                    _pending.Enqueue((layer.Name, name));
                }
            }
        }
    }

    internal bool Prepare()
    {
        long started = Stopwatch.GetTimestamp();
        int prepared = 0;
        while (prepared < 16 && (prepared == 0 || Stopwatch.GetElapsedTime(started).TotalMilliseconds < 5) && _pending.TryDequeue(out (string Layer, string Name) entry))
        {
            foreach (bool dense in new[] { false, true })
            {
                if (!_layouts.TryGetValue((entry.Layer, dense), out Dictionary<string, TextLayout2D>? layouts))
                {
                    _layouts.Add((entry.Layer, dense), layouts = new(StringComparer.Ordinal));
                }

                float size = entry.Layer == "place" ? (dense ? 13 : 16) : entry.Layer == "water_name" ? (dense ? 11 : 13) : dense ? 10 : 12;
                SRgba<float> color = entry.Layer == "water_name" ? new(0.16f, 0.36f, 0.54f, 1) : new(0.22f, 0.24f, 0.27f, 1);
                layouts.Add(entry.Name, engine.CreateLayout(entry.Name, new() { FontFamily = family, FontSize = size, Locale = "ja-JP", NormalizeForMtsdf = true }, PaintGraph2D.Solid(color)));
            }

            prepared++;
            PreparedNames++;
        }

        if (prepared == 0)
        {
            return false;
        }

        ShapingMilliseconds += Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        _revision++;
        _styles.Clear();
        return true;
    }

    internal MapStyle Style(MapDetail detail)
    {
        if (_styles.TryGetValue(detail, out MapStyle? existing))
        {
            return existing;
        }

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
        if (detail is MapDetail.Labels or MapDetail.Dense)
        {
            bool dense = detail == MapDetail.Dense;
            AddLabels("place", MapLabelPlacement.Point);
            AddLabels("water_name", MapLabelPlacement.Point);
            AddLabels("water_name", MapLabelPlacement.LineCenter);
            AddLabels("park", MapLabelPlacement.Point);
            AddLabels("transportation_name", MapLabelPlacement.Point);
            AddLabels("transportation_name", MapLabelPlacement.AlongLine);
            AddLabels("poi", MapLabelPlacement.Point);

            void AddLabels(string layer, MapLabelPlacement placement)
            {
                if (!_layouts.TryGetValue((layer, dense), out Dictionary<string, TextLayout2D>? layouts))
                {
                    return;
                }

                layers.Add(MapStyleLayer.Labels(layer, new(layouts, offset: placement == MapLabelPlacement.Point ? new(4, -7) : default, placement: placement, avoidCollisions: true, collisionPadding: dense ? 0.5f : 4, repeatDistance: placement == MapLabelPlacement.AlongLine ? (dense ? 150 : 300) : 0)));
            }
        }

        var style = new MapStyle(schema, $"openfreemap-{detail}-{_revision}", new(0.95f, 0.94f, 0.90f, 1), layers);
        _styles.Add(detail, style);
        return style;
    }

    private sealed record CatalogName(string Layer, string Name);
}
