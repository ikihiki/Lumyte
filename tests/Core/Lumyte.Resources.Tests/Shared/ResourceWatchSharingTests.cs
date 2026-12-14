using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace Lumyte.Resources.Tests;

/// <summary>Checks source-watch ownership across independent publications and unfinished builds.</summary>
public sealed partial class ResourceWatchSharingTests
{
    private static readonly ResourceId _input = new("input");
    private static readonly ResourceId _replacement = new("replacement");

    private static ResourceManager CreateManager(Source source, Stage stage, Lumyte.Memory.MemoryManager memory, ResourceExecutionHost execution)
        => new("watch-sharing", source, [stage], memory, execution.Resources, reloadOptions: new() { DebounceDelay = TimeSpan.Zero, MaximumRetryCount = 0 });

    private sealed record Value(ResourceId Input);

    private sealed class Stage : IResourceSourceStage<Value>
    {
        internal ResourceId Input { get; set; } = _input;

        internal Func<ResourceAddress, Task>? AfterSource { get; init; }

        public async ValueTask<Value> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            ResourceSourceSnapshot snapshot = await context.OpenSourceAsync(Input, cancellationToken: cancellationToken);
            if (AfterSource is { } after)
            {
                await after(context.Address);
            }

            return new(snapshot.Id);
        }

        public ValueTask ReleaseAsync(Value resource) => ValueTask.CompletedTask;
    }

    private sealed class Source : IResourceSource
    {
        public IResourceChangeSource Changes => Events;

        internal Events Events { get; } = new();

        internal ConcurrentDictionary<ResourceId, string> Revisions { get; } = new();

        public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default)
            => ValueTask.FromResult<ResourceSourceSnapshot>(new Snapshot(id, Revisions.GetOrAdd(id, "one")));

        public ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default)
            => ValueTask.FromResult<string?>(Revisions.GetOrAdd(id, "one"));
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

        internal void Notify(ResourceId id) => _changes.Writer.TryWrite(new(id, null));
    }

    private sealed class Snapshot(ResourceId id, string revision) : ResourceSourceSnapshot
    {
        public override ResourceId Id => id;

        public override string Revision => revision;

        public override long? Length => 0;

        public override bool CanReadRange => true;

        public override ValueTask<Stream> OpenReadAsync(long offset = 0, long? length = null, CancellationToken cancellationToken = default)
            => ValueTask.FromResult<Stream>(Stream.Null);

        public override ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
