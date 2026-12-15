using System.Diagnostics;
using Lumyte.Execution;
using Lumyte.Memory;
using Lumyte.Resources.Execution;

namespace Lumyte.Resources.Tests;

/// <summary>Verifies pipeline job reuse, runtime boundaries and shared dependency lifetimes.</summary>
public sealed partial class ResourcePipelineJobTests
{
    private static ResourceKey<Value> Key(string name) => new("asset", name);

    private sealed class Host : IDisposable
    {
        private readonly MemoryManager _memory = new();
        private readonly ExecutionRuntime _execution;
        private readonly List<ResourceManager> _managers = [];

        internal Host(int capacity)
        {
            Default = new(Dispatcher);
            _execution = new([Dispatcher]);
            _execution.PrepareOnCurrentHost(OwnerPlacement.Host, CpuExecutionMode.Cooperative, 1, new ExecutionOptions { MaxInFlightRuns = capacity, MaxCommands = capacity });
            _execution.StartAsync().GetAwaiter().GetResult();
        }

        internal ResourceRuntime Dispatcher { get; } = new();

        internal RecordingRuntime Default { get; }

        public void Dispose()
        {
            foreach (ResourceManager manager in _managers)
            {
                Complete(manager.DisposeAsync().AsTask());
            }

            Complete(_execution.StopAsync().AsTask());
            Complete(_memory.DisposeAsync().AsTask());
        }

        internal ResourceManager Create(IResourceStage[] stages, ResourceStageRuntime[]? bindings = null)
        {
            ResourceManager manager = new("pipeline", new UnusedSource(), stages, _memory, Default, stageRuntimes: bindings);
            _managers.Add(manager);
            return manager;
        }

        internal void Pump() => _execution.PumpJobs(1, TimeSpan.FromMilliseconds(2));

        internal void Until(Func<bool> done)
        {
            long start = Stopwatch.GetTimestamp();
            while (!done())
            {
                Pump();
                if (Stopwatch.GetElapsedTime(start) > TimeSpan.FromSeconds(10))
                {
                    throw new TimeoutException("Pipeline did not complete while pumping.");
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

        public ValueTask BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            Builds++;
            return inner.Executor.BuildAsync(context, cancellationToken);
        }

        public ValueTask ReleaseAsync(IResourceStage stage, IResourceRuntime runtime, object resource) => inner.Executor.ReleaseAsync(stage, runtime, resource);
    }

    private sealed class Environment(IResourceExecutor executor) : IResourceRuntime
    {
        public IResourceExecutor Executor => executor;
    }

    private sealed record Value(int Number);

    private sealed class Stage(Func<ResourceBuildContext, CancellationToken, ValueTask<Value>> build) : IResourceSourceStage<Value>
    {
        internal Func<Value, ValueTask> Release { get; set; } = _ => ValueTask.CompletedTask;

        public ValueTask<Value> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken) => build(context, cancellationToken);

        public ValueTask ReleaseAsync(Value value) => Release(value);
    }

    private sealed class Leaf;

    private sealed class Middle;

    private sealed class Root;

    private sealed record Node<T>(object? Input, SynchronizationContext? Job);

    private sealed class LeafStage : IResourceSourceStage<Node<Leaf>>
    {
        public ValueTask<Node<Leaf>> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
            => ValueTask.FromResult(new Node<Leaf>(null, SynchronizationContext.Current));

        public ValueTask ReleaseAsync(Node<Leaf> resource) => ValueTask.CompletedTask;
    }

    private sealed class Transform<TInput, TOutput> : IResourceTransform<Node<TInput>, Node<TOutput>>
    {
        public ResourceDependencyLifetime InputLifetime => ResourceDependencyLifetime.Resident;

        public ResourceAddress GetInput(ResourceAddress output) => output;

        public ValueTask<Node<TOutput>> BuildAsync(Node<TInput> input, ResourceBuildContext context, CancellationToken cancellationToken)
            => ValueTask.FromResult(new Node<TOutput>(input, SynchronizationContext.Current));

        public ValueTask ReleaseAsync(Node<TOutput> resource) => ValueTask.CompletedTask;
    }

    private sealed class UnusedSource : IResourceSource
    {
        public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default) => ValueTask.FromResult<string?>(null);
    }
}
