using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace Lumyte.Resources.Tests;

/// <summary>Verifies that runtime invalidation retains only owned graph provenance and retryable cleanup.</summary>
public sealed partial class ResourceInvalidationLifetimeTests
{
    private static readonly ResourceId _input = new("asset");
    private static readonly ResourceKey<Value> _key = new(_input);

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly Lumyte.Memory.MemoryManager _memory = new();
        private readonly ResourceExecutionHost _execution = new();

        internal Fixture(ResourceDependencyLifetime parentLifetime = ResourceDependencyLifetime.Resident)
        {
            Stage = new(Dependency);
            Manager = new("invalidation-lifetime", Source, [Stage, new ParentStage(parentLifetime)], _memory, _execution.Resources, [Dependency]);
        }

        internal Source Source { get; } = new();

        internal Dependency Dependency { get; } = new();

        internal Stage Stage { get; }

        internal ResourceManager Manager { get; }

        public async ValueTask DisposeAsync()
        {
            await Manager.DisposeAsync();
            await _execution.DisposeAsync();
            await _memory.DisposeAsync();
        }
    }

    private sealed record Value(ulong Version);

    private sealed record Parent(ulong InputVersion);

    private sealed class Stage(Dependency dependency) : IResourceSourceStage<Value>
    {
        internal int Builds { get; private set; }

        internal int ReleaseAttempts { get; private set; }

        internal bool FailNextRelease { get; set; }

        public async ValueTask<Value> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            Builds++;
            await context.OpenSourceAsync(_input, cancellationToken: cancellationToken);
            ulong version = dependency.Snapshot.Version;
            context.TrackRuntimeDependency(dependency.Id, version);
            return new(version);
        }

        public ValueTask ReleaseAsync(Value resource)
        {
            ReleaseAttempts++;
            if (FailNextRelease)
            {
                FailNextRelease = false;
                throw new IOException("Release must be retried.");
            }

            return ValueTask.CompletedTask;
        }
    }

    private sealed class ParentStage(ResourceDependencyLifetime lifetime) : IResourceSourceStage<Parent>
    {
        public async ValueTask<Parent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            Value input = await context.RequireAsync(_key, lifetime, cancellationToken);
            return new(input.Version);
        }

        public ValueTask ReleaseAsync(Parent resource) => ValueTask.CompletedTask;
    }

    private sealed class Dependency : IResourceRuntimeDependency
    {
        private readonly object _gate = new();
        private ResourceRuntimeSnapshot _snapshot = new(1, true, 0);

        public event EventHandler? Changed;

        public string Id => "device";

        public ResourceRuntimeSnapshot Snapshot
        {
            get
            {
                lock (_gate)
                {
                    return _snapshot;
                }
            }
        }

        internal void Set(ResourceRuntimeSnapshot snapshot)
        {
            lock (_gate)
            {
                _snapshot = snapshot;
            }

            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private sealed class Source : IResourceSource
    {
        public IResourceChangeSource Changes => Events;

        internal Events Events { get; } = new();

        public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default)
            => ValueTask.FromResult<ResourceSourceSnapshot>(new Snapshot(id));

        public ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default)
            => ValueTask.FromResult<string?>("one");
    }

    private sealed class Events : IResourceChangeSource
    {
        private readonly Channel<ResourceSourceChange> _changes = Channel.CreateUnbounded<ResourceSourceChange>();

        internal TaskCompletionSource<IResourceWatchTargets> Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async IAsyncEnumerable<ResourceSourceChange> WatchAsync(IResourceWatchTargets targets, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            Started.TrySetResult(targets);
            await foreach (ResourceSourceChange change in _changes.Reader.ReadAllAsync(cancellationToken))
            {
                yield return change;
            }
        }

        public IAsyncEnumerable<ResourceSourceChange> WatchAsync(CancellationToken cancellationToken = default)
            => _changes.Reader.ReadAllAsync(cancellationToken);
    }

    private sealed class Snapshot(ResourceId id) : ResourceSourceSnapshot
    {
        public override ResourceId Id => id;

        public override string Revision => "one";

        public override long? Length => 0;

        public override bool CanReadRange => true;

        public override ValueTask<Stream> OpenReadAsync(long offset = 0, long? length = null, CancellationToken cancellationToken = default)
            => ValueTask.FromResult<Stream>(Stream.Null);

        public override ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
