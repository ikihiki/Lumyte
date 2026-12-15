using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Channels;
using Lumyte.Memory;

namespace Lumyte.Resources.Tests;

/// <summary>Exercises automatic reload batching and worker lifetime through public resource contracts.</summary>
public sealed partial class ResourceHotReloadTests
{
    private static readonly ResourceId _asset = new("asset");
    private static readonly ResourceKey<Value> _key = new(_asset);
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(10);

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static ResourceReloadOptions ImmediateOptions() => new()
    {
        DebounceDelay = TimeSpan.Zero,
        MaximumRetryCount = 0,
        RetryDelay = TimeSpan.Zero,
    };

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly MemoryManager _memory = new();
        private readonly ResourceExecutionHost _execution = new();

        internal Fixture(ResourceReloadOptions? options = null, IResourceChangeSource? changes = null, bool throwOnCancellation = false)
        {
            Changes.ThrowOnCancellation = throwOnCancellation;
            Source = new() { Changes = changes ?? Changes };
            Manager = new("reload", Source, [Pipeline], _memory, _execution.Resources, reloadOptions: options);
            Manager.Reloaded += (_, _) => InitialCheck.TrySetResult();
        }

        internal TaskCompletionSource InitialCheck { get; } = NewSignal();

        internal ResourceManager Manager { get; }

        internal FakeSource Source { get; }

        internal FakeChanges Changes { get; } = new();

        internal Pipeline Pipeline { get; } = new();

        public async ValueTask DisposeAsync()
        {
            await Manager.DisposeAsync();
            await _execution.DisposeAsync();
            await _memory.DisposeAsync();
        }
    }

    private sealed record Value(string Text);

    private sealed class Pipeline : IResourceSourceStage<Value>
    {
        private int _builds;

        internal int Builds => Volatile.Read(ref _builds);

        internal Func<ResourceSourceSnapshot, CancellationToken, Task>? AfterSnapshot { get; set; }

        public async ValueTask<Value> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _builds);
            ResourceSourceSnapshot snapshot = await context.OpenSourceAsync(context.Address.Id, cancellationToken: cancellationToken);
            if (AfterSnapshot is not null)
            {
                await AfterSnapshot(snapshot, cancellationToken);
            }

            return new Value(snapshot.Revision);
        }

        public ValueTask ReleaseAsync(Value resource) => ValueTask.CompletedTask;
    }

    private sealed class FakeSource : IResourceSource
    {
        private string _revision = "first";

        public IResourceChangeSource? Changes { get; init; }

        internal ConcurrentQueue<ResourceId> RevisionReads { get; } = new();

        internal Func<string, CancellationToken, Task>? AfterRevision { get; set; }

        internal string Revision
        {
            get => Volatile.Read(ref _revision);
            set => Volatile.Write(ref _revision, value);
        }

        public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ValueTask.FromResult<ResourceSourceSnapshot>(new Snapshot(id, Revision));
        }

        public async ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            RevisionReads.Enqueue(id);
            string revision = Revision;
            if (AfterRevision is { } after)
            {
                await after(revision, cancellationToken);
            }

            return revision;
        }
    }

    private sealed class Snapshot(ResourceId id, string revision) : ResourceSourceSnapshot
    {
        public override ResourceId Id => id;

        public override string Revision => revision;

        public override long? Length => revision.Length;

        public override bool CanReadRange => true;

        public override ValueTask<Stream> OpenReadAsync(long offset = 0, long? length = null, CancellationToken cancellationToken = default)
            => ValueTask.FromResult<Stream>(new MemoryStream(Encoding.UTF8.GetBytes(revision)));

        public override ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FakeChanges : IResourceChangeSource
    {
        private readonly Channel<ResourceSourceChange> _changes = Channel.CreateUnbounded<ResourceSourceChange>();
        private readonly Channel<bool> _delivered = Channel.CreateUnbounded<bool>();

        internal TaskCompletionSource Started { get; } = NewSignal();

        internal TaskCompletionSource Stopped { get; } = NewSignal();

        internal bool ThrowOnCancellation { get; set; }

        public async IAsyncEnumerable<ResourceSourceChange> WatchAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            using CancellationTokenRegistration registration = ThrowOnCancellation
                ? cancellationToken.Register(() =>
                {
                    _changes.Writer.TryComplete();
                    throw new InvalidOperationException("Cancellation callback failed");
                })
                : default;
            Started.TrySetResult();
            try
            {
                // The throwing callback completes the channel itself. A separate cancellation
                // callback could resume this iterator and dispose the throwing registration
                // before cancellation invokes it.
                CancellationToken readToken = ThrowOnCancellation ? CancellationToken.None : cancellationToken;
                await foreach (ResourceSourceChange change in _changes.Reader.ReadAllAsync(readToken))
                {
                    yield return change;
                    _delivered.Writer.TryWrite(true);
                }
            }
            finally
            {
                Stopped.TrySetResult();
            }
        }

        internal async Task SendAsync(ResourceSourceChange change)
        {
            await _changes.Writer.WriteAsync(change);
            await _delivered.Reader.ReadAsync().AsTask().WaitAsync(_timeout);
        }

        internal void Complete(Exception? error = null) => _changes.Writer.Complete(error);
    }

    private sealed class SynchronousChanges : IResourceChangeSource
    {
        internal TaskCompletionSource Started { get; } = NewSignal();

        public async IAsyncEnumerable<ResourceSourceChange> WatchAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask;
            Started.TrySetResult();
            while (true)
            {
                yield return new(_asset, null);
            }
        }
    }
}
