using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;

namespace Lumyte.Maps;

/// <summary>Connects tile acquisition and tile-local drawing on the serialized map owner.</summary>
public sealed partial class MapSession
{
    private MapTileViewport? _tileViewport;
    private Task _previousDrawingDrain = Task.CompletedTask;

    /// <summary>Gets the current logical viewport extent on the map owner.</summary>
    public Vector2 ViewportSize => _viewport;

    internal bool HasTileViewport => _tileViewport is { IsDisposed: false };

    internal int TileDrawingZoom => !_spatial && !_options.SelectVisibleTiles && _entries.Count != 0 ? _entries[0].Id.Zoom : SourceZoom;

    /// <summary>Creates a single tile presenter using the session's demand, style and source revisions.</summary>
    /// <param name="text">Borrowed text context reserved for tile preparation.</param>
    /// <param name="rasterizer">Borrowed tile renderer with the application's chosen drawing components.</param>
    /// <param name="options">Command, image and retention limits per zoom generation.</param>
    /// <returns>The caller-owned viewport. Dispose after draining presentation reads and before releasing the two borrowed services.</returns>
    /// <remarks>Session shutdown cancels and awaits producers. GPU image retirement remains with the presenter.</remarks>
    public MapTileViewport CreateTileViewport(TextDrawingContext2D text, IDrawingImageRasterizer2D rasterizer, MapTileViewportOptions? options = null)
    {
        Enter(true);
        try
        {
            ArgumentNullException.ThrowIfNull(text);
            ArgumentNullException.ThrowIfNull(rasterizer);
            if (HasTileViewport)
            {
                throw new InvalidOperationException("This session already has a tile viewport.");
            }

            int preload = (_spatial || (_options.SelectVisibleTiles && _options.VirtualizeDrawingContent)) && _options.MaxPrefetchTiles > 0 ? _options.PrefetchRadius : 0;
            var viewport = new MapTileViewport(this, text, rasterizer, options ?? new(), preload);
            if (_virtualContents is not null)
            {
                // A view can switch from per-pass recording to complete tiles after adoption.
                _virtualContents.Changed -= OnVirtualContentChanged;
                _previousDrawingDrain = Task.WhenAll(_previousDrawingDrain, _virtualContents.DisposeAsync().AsTask());
                _virtualContents = null;
                _virtualLayout = null;
            }

            _tileViewport = viewport;
            _virtualObservedRevision = ulong.MaxValue;
            _demandDirty = true;
            return viewport;
        }
        finally
        {
            _entered = false;
        }
    }

    internal void Disconnect(MapTileViewport viewport)
    {
        if (!ReferenceEquals(_tileViewport, viewport) || _stopping)
        {
            return;
        }

        Enter(false);
        try
        {
            Task stop = viewport.StopAsync();
            if (!stop.IsCompletedSuccessfully)
            {
                _previousDrawingDrain = Task.WhenAll(_previousDrawingDrain, stop);
            }

            _tileViewport = null;
            _virtualObservedRevision = ulong.MaxValue;
            _demandDirty = true;
        }
        finally
        {
            _entered = false;
        }
    }

    internal MapTileState? TileSourceState(MapTileId id, out Exception? error)
    {
        error = null;
        if (id.Zoom != TileDrawingZoom || (!IsVisible(id) && !_virtualPrefetch.Contains(id)))
        {
            return null;
        }

        Entry? entry = _entries.FirstOrDefault(value => value.Id == id && (!_spatial || IsCurrent(value)));
        if (entry is null)
        {
            return _spatial && !IsDemandOverflow ? MapTileState.Loading : null;
        }

        error = entry.Error;
        return error is not null ? MapTileState.Failed : entry.Lease is null ? MapTileState.Loading : MapTileState.Preparing;
    }

    internal void RetryTileSource(MapTileId id)
    {
        Enter(true);
        try
        {
            Entry? entry = _entries.FirstOrDefault(value => value.Id == id && value.Error is not null && (!_spatial || IsCurrent(value)));
            if (entry is not null)
            {
                entry.Error = null;
                entry.Dispatched = false;
                _demandDirty = true;
                Notify();
            }
        }
        finally
        {
            _entered = false;
        }
    }

    internal MapTileViewport.View GetTileView(Vector2 offset, float scale, TextureFormat format)
    {
        EnsureAvailable();
        ValidatePoint(offset);
        if (!float.IsFinite(scale) || scale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scale));
        }

        if (_entered || _stopping)
        {
            throw new InvalidOperationException("Advance the tile viewport on the active map owner outside session callbacks.");
        }

        return new(Camera, TileDrawingZoom, _viewport, offset, scale, format, _tiles, _style);
    }
}
