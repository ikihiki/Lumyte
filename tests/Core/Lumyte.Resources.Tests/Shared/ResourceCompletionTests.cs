using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using Xunit;

namespace Lumyte.Resources.Tests;

/// <summary>Checks internal completion delivery independently of ThreadPool timing.</summary>
public sealed partial class ResourceCompletionTests
{
    private static void CompleteWithoutContext(Action complete)
    {
        SynchronizationContext? previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            complete();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    // Inspect only lock ownership; production code keeps the gate private.
    private static object Gate(ResourceManager manager)
        => typeof(ResourceManager).GetField("_gate", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(manager)!;

    private sealed class HostContext : SynchronizationContext
    {
        private readonly int _thread = Environment.CurrentManagedThreadId;
        private readonly ConcurrentQueue<(SendOrPostCallback Callback, object? State)> _pending = new();
        private int _foreignPosts;

        internal int ForeignPosts => Volatile.Read(ref _foreignPosts);

        public override void Post(SendOrPostCallback callback, object? state)
        {
            if (Environment.CurrentManagedThreadId != _thread)
            {
                Interlocked.Increment(ref _foreignPosts);
            }

            _pending.Enqueue((callback, state));
        }

        internal void Run(Action action)
        {
            SynchronizationContext? previous = Current;
            SetSynchronizationContext(this);
            try
            {
                action();
            }
            finally
            {
                SetSynchronizationContext(previous);
            }
        }

        internal void Until(Func<bool> done)
        {
            long started = Stopwatch.GetTimestamp();
            while (!done())
            {
                if (_pending.TryDequeue(out (SendOrPostCallback Callback, object? State) work))
                {
                    Run(() => work.Callback(work.State));
                }
                else
                {
                    Thread.Sleep(1);
                }

                Assert.True(Stopwatch.GetElapsedTime(started) < TimeSpan.FromSeconds(10), "Pipeline stalled.");
            }
        }
    }

    private sealed class InlineRuntime : IResourceRuntime, IResourceExecutor
    {
        public IResourceExecutor Executor => this;

        public ValueTask BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
            => context.ExecuteAsync(cancellationToken);

        public ValueTask ReleaseAsync(IResourceStage stage, IResourceRuntime runtime, object resource) => stage.ReleaseAsync(resource, runtime);
    }

    private sealed class Value;

    private sealed class Stage(Func<ResourceBuildContext, ValueTask<Value>> build) : IResourceSourceStage<Value>
    {
        public ValueTask<Value> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken) => build(context);

        public ValueTask ReleaseAsync(Value resource) => ValueTask.CompletedTask;
    }

    private sealed class Source : IResourceSource
    {
        internal TaskCompletionSource<ResourceSourceSnapshot> Ready { get; } = new();

        public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default) => new(Ready.Task);

        public ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default) => ValueTask.FromResult<string?>("1");
    }

    private sealed class Snapshot : ResourceSourceSnapshot
    {
        public override ResourceId Id => new("asset");

        public override string Revision => "1";

        public override long? Length => 0;

        public override bool CanReadRange => true;

        public override ValueTask<Stream> OpenReadAsync(long offset = 0, long? length = null, CancellationToken cancellationToken = default)
            => ValueTask.FromResult<Stream>(new MemoryStream());

        public override ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
