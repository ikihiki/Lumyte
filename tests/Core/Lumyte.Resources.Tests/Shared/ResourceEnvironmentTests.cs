using System.Collections.Concurrent;
using Xunit;

namespace Lumyte.Resources.Tests;

/// <summary>Checks the environment configuration captured by the manager.</summary>
public sealed partial class ResourceEnvironmentTests
{
    private sealed class Environment(IResourceExecutor executor, Provider first, Provider second) : IResourceRuntime
    {
        public IResourceExecutor Executor { get; set; } = executor;

        public IReadOnlyList<IResourceRuntimeDependency> Dependencies => Declared;

        internal List<IResourceRuntimeDependency> Declared { get; } = [first, second, first];

        internal Provider First => first;

        internal Provider Second => second;
    }

    private sealed class RejectedExecutor : IResourceExecutor
    {
        public ValueTask BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
            => throw new InvalidOperationException("The replaced executor must not receive work.");

        public ValueTask ReleaseAsync(IResourceStage stage, IResourceRuntime runtime, object resource)
            => throw new InvalidOperationException("The replaced executor must not receive cleanup.");
    }

    private sealed class Provider(string id) : IResourceRuntimeDependency
    {
        private EventHandler? _changed;

        public event EventHandler? Changed
        {
            add
            {
                _changed += value;
                Subscriptions++;
            }

            remove
            {
                _changed -= value;
                Subscriptions--;
            }
        }

        public string Id => id;

        public object Identity { get; } = new();

        public ResourceRuntimeSnapshot Snapshot { get; private set; } = new(1, true, 0);

        internal int Subscriptions { get; private set; }

        internal void InvalidateAndAdvance()
        {
            Snapshot = new(Snapshot.Version + 1, true, Snapshot.Version);
            _changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private sealed record Value(Environment Runtime, ulong FirstVersion, ulong SecondVersion);

    private sealed class Stage : IResourceSourceStage<Value, Environment>
    {
        internal ConcurrentQueue<Value> Released { get; } = new();

        public ValueTask<Value> BuildAsync(Environment runtime, ResourceBuildContext context, CancellationToken cancellationToken)
        {
            ulong first = runtime.First.Snapshot.Version;
            ulong second = runtime.Second.Snapshot.Version;
            context.TrackRuntimeDependency(runtime.First.Id, first, providerIdentity: runtime.First.Identity);
            context.TrackRuntimeDependency(runtime.Second.Id, second, providerIdentity: runtime.Second.Identity);
            return ValueTask.FromResult(new Value(runtime, first, second));
        }

        public ValueTask ReleaseAsync(Value resource, Environment runtime)
        {
            Assert.Same(resource.Runtime, runtime);
            Released.Enqueue(resource);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class UnusedSource : IResourceSource
    {
        public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default) => ValueTask.FromResult<string?>(null);
    }
}
