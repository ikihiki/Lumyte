using Lumyte.Graphics.Drawing2D;
using Lumyte.Maps;
using Lumyte.Maps.Mvt;
using Lumyte.Maps.Sample;
using Lumyte.Memory;
using Lumyte.Resources;

namespace Lumyte.Documentation.Examples;

/// <summary>Owns a single, offline vector tile and an independent camera for a map lesson.</summary>
public sealed class PreviewMap : IDisposable
{
    private readonly MemoryManager _memory = new();
    private readonly ResourceManager _resources;
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="PreviewMap"/> class.</summary>
    public PreviewMap()
    {
        var registration = new InMemoryMvtRegistration(
            "handmade",
            "v1",
            new MapTileLoadProfile("playground"),
            new Dictionary<MapTileId, ReadOnlyMemory<byte>> { [new(0, 0, 0)] = LocalFixture.CreateTile() });
        _resources = new ResourceManager(
            "map-playground",
            new InMemoryMvtSource(registration),
            [new MvtResourceStage(registration)],
            _memory,
            new TileRuntime());
        var style = new MapStyle(
            MvtDecoder.SchemaId,
            "v1",
            new(0.94f, 0.93f, 0.88f, 1),
            [
                new("water", new(0.40f, 0.73f, 0.88f, 1)),
                new("buildings", new(0.85f, 0.47f, 0.34f, 1)),
                new("roads", new(0.2f, 0.2f, 0.2f, 1), new StrokeStyle2D { Width = 12 }),
                new("roads", new(1, 0.9f, 0.6f, 1), new StrokeStyle2D { Width = 7 }),
            ]);
        Session = new(_resources, new Tiles(registration), style, new(), [new(0, 0, 0)]);
        Session.SetCamera(new(0, 0, 0));
        Session.SetViewport(new(320, 180));
    }

    /// <summary>Gets the session borrowed by the drawing or UI example.</summary>
    public MapSession Session { get; }

    /// <summary>Adopts the tile before taking the first snapshot, yielding to the browser between updates.</summary>
    /// <returns>A task that completes when the tile is available.</returns>
    public async Task PrepareAsync()
    {
        for (int attempt = 0; attempt < 500; attempt++)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            Session.Advance();
            if (Session.PublishedTiles == 1)
            {
                return;
            }

            if (Session.Failures.Count != 0)
            {
                throw new InvalidOperationException("The local map tile could not be loaded.", Session.Failures[0]);
            }

            await Task.Delay(4);
        }

        throw new TimeoutException("The local map tile did not load.");
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            Task cleanup = RetireAsync();
            if (!OperatingSystem.IsBrowser() || cleanup.IsCompleted)
            {
                cleanup.GetAwaiter().GetResult();
            }
        }
    }

    private async Task RetireAsync()
    {
        try
        {
            await Session.DisposeAsync();
        }
        finally
        {
            await _resources.DisposeAsync();
            await _memory.DisposeAsync();
        }
    }

    // No external I/O or worker threads for this single, in-memory fixture.
    private sealed class TileRuntime : IResourceRuntime, IResourceExecutor
    {
        public IResourceExecutor Executor => this;

        public ValueTask BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken) => context.ExecuteAsync(cancellationToken);

        public ValueTask ReleaseAsync(IResourceStage stage, IResourceRuntime runtime, object resource) => stage.ReleaseAsync(resource, runtime);
    }

    private sealed class Tiles(InMemoryMvtRegistration registration) : MapTileSet(
        "handmade", "v1", MvtDecoder.SchemaId, 0, 2, "Hand-authored Lumyte fixture; no OSM data", registration.Profile)
    {
        public override ResourceKey<MapTileContent> GetKey(MapTileId id) => registration.GetKey(id);
    }
}
