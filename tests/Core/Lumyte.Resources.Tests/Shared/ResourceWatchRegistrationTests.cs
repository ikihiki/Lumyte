using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Lumyte.Memory.DependencyInjection;
using Lumyte.Resources.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Lumyte.Resources.Tests;

/// <summary>Exercises shared watcher ownership, shutdown ordering and notification filtering through public contracts.</summary>
public sealed partial class ResourceWatchRegistrationTests
{
    private static readonly ResourceId _known = new("asset");
    private static readonly ResourceKey<Value> _key = new(_known);

    private static ServiceCollection CreateServices(WatchState state)
    {
        ServiceCollection services = new();
        services.AddSingleton(state);
        services.AddMemoryManagement();
        services.AddResources(builder => builder.UseSource<TrackedSource>()
            .AddSourcePipeline<Value, ValueStage>()
            .ConfigureHotReload(new ResourceReloadOptions()));

        return services;
    }

    private sealed class WatchState
    {
        private string _revision = "one";

        internal ConcurrentQueue<BlockingChangeSource> ChangeSources { get; } = new();

        internal ConcurrentQueue<ResourceId> RevisionReads { get; } = new();

        internal ConcurrentQueue<string> Events { get; } = new();

        internal TaskCompletionSource BuildEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal TaskCompletionSource BuildCancelled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal string Revision
        {
            get => Volatile.Read(ref _revision);
            set => Volatile.Write(ref _revision, value);
        }

        internal bool EnableChanges { get; init; } = true;

        internal bool BlockReload { get; set; }

        internal Exception? WatchFailure { get; init; }

        internal int SourceDisposals { get; set; }
    }

    private sealed class BlockingChangeSource : IResourceChangeSource, IAsyncDisposable
    {
        private readonly WatchState _state;
        private readonly Channel<ResourceSourceChange> _changes = Channel.CreateUnbounded<ResourceSourceChange>();

        public BlockingChangeSource(WatchState state)
        {
            _state = state;
            state.ChangeSources.Enqueue(this);
        }

        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal int WatchCount { get; private set; }

        internal int StopCount { get; private set; }

        internal int DisposeCount { get; private set; }

        internal bool DisposedBeforeStop { get; private set; }

        internal IResourceWatchTargets? Targets { get; private set; }

        public IAsyncEnumerable<ResourceSourceChange> WatchAsync(IResourceWatchTargets targets, CancellationToken cancellationToken = default)
        {
            Targets = targets;
            return WatchAsync(cancellationToken);
        }

        public async IAsyncEnumerable<ResourceSourceChange> WatchAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            WatchCount++;
            Started.TrySetResult();
            try
            {
                if (_state.WatchFailure is { } failure)
                {
                    throw failure;
                }

                await foreach (ResourceSourceChange change in _changes.Reader.ReadAllAsync(cancellationToken))
                {
                    yield return change;
                }
            }
            finally
            {
                StopCount++;
                _state.Events.Enqueue("watch stopped");
            }
        }

        public ValueTask DisposeAsync()
        {
            DisposeCount++;
            DisposedBeforeStop |= WatchCount != StopCount;
            return ValueTask.CompletedTask;
        }

        internal void Notify(ResourceSourceChange change) => Assert.True(_changes.Writer.TryWrite(change));
    }

    private sealed class TrackedSource(WatchState state) : IResourceSource, IAsyncDisposable
    {
        public IResourceChangeSource? Changes { get; } = state.EnableChanges ? new BlockingChangeSource(state) : null;

        public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default)
        {
            Assert.Equal(_known, id);
            return ValueTask.FromResult<ResourceSourceSnapshot>(new Snapshot(state.Revision));
        }

        public ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default)
        {
            state.RevisionReads.Enqueue(id);
            if (id != _known)
            {
                throw new IOException("Untracked files must not be read while revalidating loaded resources.");
            }

            return ValueTask.FromResult<string?>(state.Revision);
        }

        public async ValueTask DisposeAsync()
        {
            state.SourceDisposals++;
            if (Changes is IAsyncDisposable changes)
            {
                await changes.DisposeAsync();
            }
        }
    }

    private sealed class Snapshot(string revision) : ResourceSourceSnapshot
    {
        public override ResourceId Id => _known;

        public override string Revision => revision;

        public override long? Length => 0;

        public override bool CanReadRange => true;

        public override ValueTask<Stream> OpenReadAsync(long offset = 0, long? length = null, CancellationToken cancellationToken = default)
            => ValueTask.FromResult<Stream>(new MemoryStream());

        public override ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class Parent(string revision)
    {
        internal string Revision { get; } = revision;
    }

    private sealed class ParentStage : IResourceSourceStage<Parent>
    {
        public async ValueTask<Parent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            Value input = await context.RequireAsync(_key, ResourceDependencyLifetime.Build, cancellationToken);
            return new(input.Revision);
        }

        public ValueTask ReleaseAsync(Parent resource) => ValueTask.CompletedTask;
    }

    private sealed class Value(string revision)
    {
        internal string Revision { get; } = revision;
    }

    private sealed class ValueStage(WatchState state) : IResourceSourceStage<Value>
    {
        public async ValueTask<Value> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            ResourceSourceSnapshot source = await context.OpenSourceAsync(context.Address.Id, cancellationToken: cancellationToken);
            if (source.Revision == "two" && state.BlockReload)
            {
                state.BuildEntered.TrySetResult();
                try
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    state.Events.Enqueue("build cancelled");
                    state.BuildCancelled.TrySetResult();
                    throw;
                }
            }

            return new(source.Revision);
        }

        public ValueTask ReleaseAsync(Value resource)
        {
            state.Events.Enqueue($"release {resource.Revision}");
            return ValueTask.CompletedTask;
        }
    }
}
