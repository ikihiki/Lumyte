using System.Diagnostics;
using Lumyte.Execution;
using Lumyte.Memory;
using Lumyte.Resources.Execution;

namespace Lumyte.Resources.Tests;

/// <summary>Verifies default job dispatch, asynchronous stage progress and resource runtime ownership.</summary>
public sealed partial class ResourceRuntimeTests
{
    private static ResourceKey<Value> Key(string selector) => new("asset", selector);

    private sealed class CooperativeHost : IDisposable
    {
        private readonly MemoryManager _memory = new();
        private readonly ExecutionRuntime _execution;

        internal CooperativeHost(IResourceStage stage, IResourceRuntimeDependency? dependency = null, ExecutionOptions? options = null)
        {
            var runtime = new ResourceRuntime();
            _execution = new ExecutionRuntime([runtime]);
            _execution.PrepareOnCurrentHost(OwnerPlacement.Host, CpuExecutionMode.Cooperative, 1, options ?? new ExecutionOptions());
            Complete(_execution.StartAsync().AsTask());
            Dispatcher = new RecordingRuntime(runtime);
            Manager = new ResourceManager("test", new UnusedSource(), [stage], _memory, Dispatcher, dependency is null ? [] : [dependency]);
        }

        internal ResourceManager Manager { get; }

        internal RecordingRuntime Dispatcher { get; }

        public void Dispose()
        {
            Until(() =>
            {
                try
                {
                    Complete(Manager.DisposeAsync().AsTask());
                    return true;
                }
                catch (InvalidOperationException)
                {
                    return false;
                }
            });
            Complete(_execution.StopAsync().AsTask());
            Complete(_memory.DisposeAsync().AsTask());
        }

        internal ResourceManager CreateSiblingManager(IResourceStage stage)
            => new("sibling", new UnusedSource(), [stage], _memory, Dispatcher);

        internal void Until(Func<bool> done)
        {
            long start = Stopwatch.GetTimestamp();
            while (!done())
            {
                _execution.PumpJobs(16, TimeSpan.FromMilliseconds(2));
                if (Stopwatch.GetElapsedTime(start) > TimeSpan.FromSeconds(10))
                {
                    throw new TimeoutException("Resource jobs did not complete while the host was pumping.");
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

    private sealed class RecordingRuntime(IResourceRuntime inner) : IResourceRuntime, IResourceExecutor
    {
        public IResourceExecutor Executor => this;

        public bool ShouldYield => inner.Executor.ShouldYield;

        internal int Builds { get; private set; }

        internal int Releases { get; private set; }

        public ValueTask BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            Builds++;
            return inner.Executor.BuildAsync(context, cancellationToken);
        }

        public ValueTask ReleaseAsync(IResourceStage stage, IResourceRuntime runtime, object resource)
        {
            Releases++;
            return inner.Executor.ReleaseAsync(stage, runtime, resource);
        }
    }

    private sealed class Value(string label)
    {
        internal string Label { get; } = label;
    }

    private sealed class Stage(Func<ResourceBuildContext, CancellationToken, ValueTask<Value>> build) : IResourceSourceStage<Value>
    {
        internal Func<Value, ValueTask> Release { get; set; } = _ => ValueTask.CompletedTask;

        public ValueTask<Value> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken) => build(context, cancellationToken);

        public ValueTask ReleaseAsync(Value resource) => Release(resource);
    }

    private sealed class ConstantStage : IResourceSourceStage<Value>
    {
        public ValueTask<Value> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken) => ValueTask.FromResult(new Value("constant"));

        public ValueTask ReleaseAsync(Value resource) => ValueTask.CompletedTask;
    }

    private sealed class UnusedSource : IResourceSource
    {
        public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default) => ValueTask.FromResult<string?>(null);
    }

    private sealed class DeviceDependency : IResourceRuntimeDependency
    {
        public event EventHandler? Changed;

        public string Id => "device";

        public ResourceRuntimeSnapshot Snapshot { get; private set; } = new(1, true, 0);

        internal void Advance()
        {
            Snapshot = new(Snapshot.Version + 1, true, 0);
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
