using System.Collections.Concurrent;
using System.Diagnostics;
using Lumyte.Execution;
using Lumyte.Memory;
using Lumyte.Resources.Execution;

namespace Lumyte.Resources.Tests;

/// <summary>Verifies that streaming uses the configured CPU jobs and cooperative host.</summary>
public sealed partial class ResourceStreamJobTests
{
    private static readonly ResourceKey<Factory> _key = new("stream");
    private static readonly ResourceStreamOptions _options = new() { BlockSize = 4, MaxBufferedBlocks = 1 };

    private sealed class Host : IDisposable
    {
        private readonly MemoryManager _memory = new();
        private readonly ExecutionRuntime _execution;
        private readonly List<ResourceStreamSession<int>> _sessions = [];
        private readonly CpuExecutionMode _mode;

        internal Host(int capacity = 8, CpuExecutionMode mode = CpuExecutionMode.Cooperative, State? state = null, bool useOverride = false)
        {
            State = state ?? new();
            _mode = mode;
            var dispatcher = new ResourceRuntime();
            Default = new(dispatcher);
            Override = new(dispatcher);
            _execution = new([dispatcher]);
            _execution.PrepareOnCurrentHost(OwnerPlacement.Host, mode, 1, new ExecutionOptions { MaxInFlightRuns = capacity, MaxCommands = capacity });
            _execution.StartAsync().GetAwaiter().GetResult();
            Manager = new("streams", new UnusedSource(), [new Stage(State)], _memory, Default, stageRuntimes: useOverride ? [new(typeof(Factory), Override)] : null);
        }

        internal State State { get; }

        internal ResourceManager Manager { get; }

        internal RecordingRuntime Default { get; }

        internal RecordingRuntime Override { get; }

        internal ulong CommittedBytes => _memory.GetSnapshot(new("cpu")).CommittedBytes;

        public void Dispose()
        {
            foreach (ResourceStreamSession<int> session in _sessions)
            {
                Complete(session.DisposeAsync().AsTask());
            }

            Complete(Manager.DisposeAsync().AsTask());
            Complete(_execution.StopAsync().AsTask());
            Complete(_memory.DisposeAsync().AsTask());
        }

        internal Task<ResourceStreamSession<int>> OpenAsync(ResourceStreamOptions? options = null, CancellationToken cancellationToken = default) => Manager.OpenStreamAsync<Factory, int>(_key, options ?? _options, cancellationToken).AsTask();

        internal ResourceStreamSession<int> Track(ResourceStreamSession<int> session)
        {
            _sessions.Add(session);
            return session;
        }

        internal void Until(Func<bool> done)
        {
            long started = Stopwatch.GetTimestamp();
            while (!done())
            {
                if (_mode == CpuExecutionMode.Cooperative)
                {
                    _execution.PumpJobs(1, TimeSpan.FromMilliseconds(2));
                }

                if (Stopwatch.GetElapsedTime(started) > TimeSpan.FromSeconds(10))
                {
                    throw new TimeoutException("Streaming did not complete while its execution runtime was running.");
                }

                Thread.Sleep(1);
            }
        }

        internal void Complete(Task task)
        {
            Until(() => task.IsCompleted);
            task.GetAwaiter().GetResult();
        }

        internal T Complete<T>(Task<T> task)
        {
            Complete((Task)task);
            return task.GetAwaiter().GetResult();
        }
    }

    private sealed class RecordingRuntime(IResourceExecutor inner) : IResourceRuntime, IResourceExecutor
    {
        private int _streams;

        public IResourceExecutor Executor => this;

        public bool ShouldYield => inner.ShouldYield;

        internal int Streams => Volatile.Read(ref _streams);

        public ValueTask BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken) => inner.BuildAsync(context, cancellationToken);

        public ValueTask ReleaseAsync(IResourceStage stage, IResourceRuntime runtime, object resource) => inner.ReleaseAsync(stage, runtime, resource);

        public ValueTask StreamAsync(IResourceStreamWork work, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _streams);
            return inner.StreamAsync(work, cancellationToken);
        }
    }

    private sealed class State
    {
        private int _activeDecoders;
        private int _maximumDecoders;

        internal int Builds => Calls.Count(static call => call.Operation == "build");

        internal int Opened => Calls.Count(static call => call.Operation == "open");

        internal int Reads => Calls.Count(static call => call.Operation == "read");

        internal int Decoded => Calls.Count(static call => call.Operation == "decoded");

        internal int Seeks => Calls.Count(static call => call.Operation == "seek");

        internal int Disposed => Calls.Count(static call => call.Operation == "dispose");

        internal int MaximumDecoders => Volatile.Read(ref _maximumDecoders);

        internal ConcurrentQueue<(string Operation, SynchronizationContext? Context, int Thread)> Calls { get; } = new();

        internal TaskCompletionSource? ReadGate { get; init; }

        internal TaskCompletionSource? SeekReadGate { get; init; }

        internal int DecodeMilliseconds { get; init; }

        internal void Record(string operation) => Calls.Enqueue((operation, SynchronizationContext.Current, Environment.CurrentManagedThreadId));

        internal void EnterDecoder()
        {
            int active = Interlocked.Increment(ref _activeDecoders);
            int previous;
            do
            {
                previous = Volatile.Read(ref _maximumDecoders);
            }
            while (active > previous && Interlocked.CompareExchange(ref _maximumDecoders, active, previous) != previous);
        }

        internal void ExitDecoder() => Interlocked.Decrement(ref _activeDecoders);
    }

    private sealed class Stage(State state) : IResourceSourceStage<Factory>
    {
        public ValueTask<Factory> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            state.Record("build");
            return new(new Factory(state));
        }

        public ValueTask ReleaseAsync(Factory resource) => ValueTask.CompletedTask;
    }

    private sealed class Factory(State state) : IResourceStream<int>
    {
        public ValueTask<IResourceStreamReader<int>> OpenReaderAsync(ResourceStreamOptions options, IMemoryScope memory, CancellationToken cancellationToken = default)
        {
            state.Record("open");
            return new(new Reader(state));
        }
    }

    private sealed class Reader(State state) : IResourceStreamReader<int>
    {
        private int _position;
        private bool _waited;
        private bool _hasSought;

        public bool CanSeek => true;

        public async ValueTask<int> ReadAsync(Memory<int> destination, CancellationToken cancellationToken = default)
        {
            state.Record("read");
            TaskCompletionSource? gate = _hasSought ? state.SeekReadGate : state.ReadGate;
            if (!_waited && gate is not null)
            {
                _waited = true;
                await gate.Task.WaitAsync(cancellationToken);
                state.Record("continue");
            }

            cancellationToken.ThrowIfCancellationRequested();
            state.EnterDecoder();

            try
            {
                if (state.DecodeMilliseconds > 0)
                {
                    Thread.Sleep(state.DecodeMilliseconds);
                }

                for (int index = 0; index < destination.Length; index++)
                {
                    destination.Span[index] = _position++;
                }

                state.Record("decoded");
                return destination.Length;
            }
            finally
            {
                state.ExitDecoder();
            }
        }

        public ValueTask SeekAsync(ulong elementOffset, CancellationToken cancellationToken = default)
        {
            state.Record("seek");
            _position = checked((int)elementOffset);
            _hasSought = true;
            _waited = false;
            return ValueTask.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            state.Record("dispose");
            return ValueTask.CompletedTask;
        }
    }

    private sealed class UnusedSource : IResourceSource
    {
        public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default) => ValueTask.FromResult<string?>(null);
    }
}
