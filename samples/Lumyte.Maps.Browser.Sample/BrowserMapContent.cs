using Lumyte.Maps.Mvt;
using Lumyte.Maps.UI;
using Lumyte.Resources;
using Lumyte.UI.Application;

namespace Lumyte.Maps.Browser.Sample;

/// <summary>Owns one CPU-only map session through the public application lifetime hooks.</summary>
public sealed class BrowserMapContent : IUiApplicationContent, IUiApplicationGraphicsContent
{
    private readonly MapSession _map;

    /// <summary>Initializes a new instance of the <see cref="BrowserMapContent"/> class.</summary>
    /// <param name="resources">Borrowed application manager.</param>
    /// <param name="registration">Explicit immutable in-memory fixture source registration.</param>
    public BrowserMapContent(ResourceManager resources, InMemoryMvtRegistration registration)
    {
        MapStyle style = MapLibreStyle.Parse(
            """
            {"version":8,"sources":{"handmade":{"type":"vector"}},"layers":[
              {"id":"background","type":"background","paint":{"background-color":"rgb(239.7,237.15,224.4)"}},
              {"id":"water","type":"fill","source":"handmade","source-layer":"water","paint":{"fill-color":"rgb(51,127.5,204)","fill-opacity":["interpolate",["linear"],["zoom"],0,0.6,2,0.6]}},
              {"id":"buildings","type":"fill","source":"handmade","source-layer":"buildings","paint":{"fill-color":"rgb(178.5,76.5,51)","fill-opacity":0.7}},
              {"id":"roads-casing","type":"line","source":"handmade","source-layer":"roads","paint":{"line-color":"rgb(51,51,51)","line-width":12}},
              {"id":"roads","type":"line","source":"handmade","source-layer":"roads","paint":{"line-color":"rgb(255,229.5,153)","line-width":7}}
            ]}
            """,
            MvtDecoder.SchemaId,
            "maplibre-browser-v1",
            "handmade");
        _map = new(resources, new FixtureTileSet(registration), style, new MapSessionOptions { SelectVisibleTiles = true }, [new(0, 0, 0), new(1, 0, 0), new(1, 0, 1), new(1, 1, 0), new(1, 1, 1), new(2, 1, 1)]);
        _map.SetCamera(new(0, 0, 0));
    }

    /// <summary>Gets the adopted finite-universe tile count.</summary>
    public int PublishedTiles => _map.PublishedTiles;

    /// <summary>Gets the current interaction camera for the bounded smoke oracle.</summary>
    public MapCamera Camera => _map.Camera;

    /// <summary>Gets a value indicating whether the in-memory tile was adopted for the bounded smoke oracle.</summary>
    public bool HasLoadedTile => _map.PublishedTiles > 0;

    /// <inheritdoc/>
    public bool IsStopped => _map.IsStopped;

    /// <inheritdoc/>
    public ValueTask InitializeAsync(UiApplicationWindowContext context, CancellationToken cancellationToken)
    {
        BrowserProbe.Context = context;
        return context.View.SetInitialRootAsync(new MapView { Session = _map, ClipToBounds = true, TestId = "map" }, cancellationToken);
    }

    /// <inheritdoc/>
    public void Advance() => _map.Advance();

    /// <inheritdoc/>
    public void BeginStop() => _map.BeginStop();

    /// <inheritdoc/>
    public ValueTask RetireAsync() => _map.DisposeAsync();

    /// <inheritdoc/>
    public ValueTask ReleaseAsync() => ValueTask.CompletedTask;

    /// <inheritdoc/>
    public ValueTask RebuildGraphicsAsync(UiApplicationWindowContext context) => ValueTask.CompletedTask;

    private sealed class FixtureTileSet(InMemoryMvtRegistration registration) : MapTileSet(
        "handmade", "v1", MvtDecoder.SchemaId, 0, 2, "Hand-authored Lumyte fixture; no OSM data", registration.Profile)
    {
        public override ResourceKey<MapTileContent> GetKey(MapTileId id) => registration.GetKey(id);
    }
}
