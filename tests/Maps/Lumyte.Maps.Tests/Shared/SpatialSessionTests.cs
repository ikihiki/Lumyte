using System.Collections.Concurrent;
using Lumyte.Execution;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Deterministic spatial admission, completion and actual resource retirement checks.</summary>
public sealed partial class SpatialSessionTests
{
    private static MapSessionOptions Options() => new()
    {
        MaxPendingTiles = 16,
        MaxResidentTiles = 16,
        MaxInFlightTiles = 4,
        MaxCompletedTiles = 4,
        MaxPublicationsPerAdvance = 1,
        MaxResidentCpuBytes = 4096,
        MaxPrefetchTiles = 0,
        PrefetchRadius = 0,
        MaxFallbackDepth = 0,
    };

    private static MapCamera CameraAt(double x, double y) => new((x / 4 * 360) - 180, Math.Atan(Math.Sinh(Math.PI * (1 - (2 * y / 4)))) * 180 / Math.PI, 2);

    private static async Task PumpAsync(MapSession map, Func<bool> condition)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!condition())
        {
            deadline.Token.ThrowIfCancellationRequested();
            int before = map.PublishedTiles;
            map.Advance();
            Assert.InRange(map.PublishedTiles - before, -16, 1);
            await Task.Delay(1, deadline.Token);
        }
    }

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly MemoryManager _memory = new();

        internal Fixture()
        {
            Manager = new("spatial-tests", new Source(), [Stage], _memory, Runtime);
        }

        internal Stage Stage { get; } = new();

        internal Runtime Runtime { get; } = new();

        internal Tiles Tiles { get; } = new();

        internal ResourceManager Manager { get; }

        public async ValueTask DisposeAsync()
        {
            Stage.CompleteAll();
            Stage.AllowReleases();
            await Manager.TrimAsync();
            await Manager.DisposeAsync();
            await _memory.DisposeAsync();
        }

        internal MapSession Create(MapSessionOptions options) => new(Manager, Tiles, new("test", "v1", new(0, 0, 0, 1), []), options);
    }

    private sealed class Tiles(string version = "v1", string? expectedRevision = null, int minZoom = 2) : MapTileSet("dataset", version, "test", minZoom, 2, "handmade", new("spatial-test", maxReservationBytesPerTile: 256))
    {
        public override ResourceKey<MapTileContent> GetKey(MapTileId id) => new($"{Id}/{ContentVersion}/{id.Zoom}/{id.X}/{id.Y}", variant: LoadProfile.Fingerprint);

        public override string? GetExpectedSourceRevision(MapTileId id) => expectedRevision;
    }

    private sealed class Source : IResourceSource
    {
        public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default) => ValueTask.FromResult<string?>("v1");
    }

    private sealed class Stage : IResourceSourceStage<MapTileContent>
    {
        private readonly ConcurrentDictionary<ResourceAddress, TaskCompletionSource<MapTileContent>> _gates = new();
        private readonly ConcurrentDictionary<MapTileContent, ResourceAddress> _addresses = new(ReferenceEqualityComparer.Instance);
        private readonly ConcurrentQueue<ResourceAddress> _started = new();
        private readonly ConcurrentQueue<ResourceAddress> _releaseAttempts = new();
        private readonly ConcurrentQueue<ResourceAddress> _releases = new();
        private readonly TaskCompletionSource _releaseGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private volatile bool _completeAll;

        internal IReadOnlyList<ResourceAddress> Started => _started.ToArray();

        internal IReadOnlyList<ResourceAddress> ReleaseAttempts => _releaseAttempts.ToArray();

        internal IReadOnlyList<ResourceAddress> Releases => _releases.ToArray();

        internal bool HoldReleases { get; set; }

        internal bool ThrowReleaseOnce { get; set; }

        public async ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            ResourceAddress address = context.Address;
            TaskCompletionSource<MapTileContent> gate = Gate(address);
            _started.Enqueue(address);
            if (_completeAll)
            {
                Complete(address);
            }

            // Intentionally ignore cancellation: accepted work must remain terminally owned.
            return await gate.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }

        public async ValueTask ReleaseAsync(MapTileContent resource)
        {
            ResourceAddress address = _addresses[resource];
            _releaseAttempts.Enqueue(address);
            if (HoldReleases)
            {
                await _releaseGate.Task.WaitAsync(TimeSpan.FromSeconds(10));
            }

            if (ThrowReleaseOnce)
            {
                ThrowReleaseOnce = false;
                throw new InvalidOperationException("one cleanup failure");
            }

            _releases.Enqueue(address);
        }

        internal bool IsCompleted(ResourceAddress address) => Gate(address).Task.IsCompleted;

        internal void Complete(ResourceAddress address, string revision = "v1")
        {
            var content = new MapTileContent([], revision, 128, 256);
            _addresses.TryAdd(content, address);
            Gate(address).TrySetResult(content);
        }

        internal void CompleteAll()
        {
            _completeAll = true;
            foreach (ResourceAddress address in _gates.Keys)
            {
                Complete(address);
            }
        }

        internal void AllowReleases()
        {
            HoldReleases = false;
            _releaseGate.TrySetResult();
        }

        private TaskCompletionSource<MapTileContent> Gate(ResourceAddress address) => _gates.GetOrAdd(address, static _ => new(TaskCreationOptions.RunContinuationsAsynchronously));
    }

    private sealed class StageCompletion(Stage stage) : IDisposable
    {
        public void Dispose()
        {
            stage.CompleteAll();
            stage.AllowReleases();
        }
    }

    private sealed class Runtime : IResourceRuntime, IResourceExecutor
    {
        public IResourceExecutor Executor => this;

        internal bool RejectOnce { get; set; }

        public ValueTask BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            if (RejectOnce)
            {
                RejectOnce = false;
                return ValueTask.FromException(new ExecutionQueueFullException("deterministic queue rejection"));
            }

            return context.ExecuteAsync(cancellationToken);
        }

        public ValueTask ReleaseAsync(IResourceStage stage, IResourceRuntime runtime, object resource) => stage.ReleaseAsync(resource, runtime);
    }
}
