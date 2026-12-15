using System.Collections.Concurrent;
using Xunit;

namespace Lumyte.Resources.Tests;

/// <summary>Verifies per-stage execution selection and the lifetime of selected runtime services.</summary>
public sealed partial class ResourceStageRuntimeTests
{
    private sealed class RecordingRuntime(IResourceRuntime inner, string id, object? identity = null) : IResourceRuntime, IResourceExecutor, IResourceRuntimeDependency
    {
        private EventHandler? _changed;
        private int _builds;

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

        public object Identity => identity ?? this;

        public ResourceRuntimeSnapshot Snapshot { get; private set; } = new(1, true, 0);

        public IReadOnlyList<IResourceRuntimeDependency> Dependencies => [this];

        public IResourceExecutor Executor => this;

        public bool ShouldYield => inner.Executor.ShouldYield;

        internal int Builds => Volatile.Read(ref _builds);

        internal int Subscriptions { get; private set; }

        internal ConcurrentQueue<object> Released { get; } = new();

        public ValueTask BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            Assert.Same(this, context.Runtime);
            Interlocked.Increment(ref _builds);
            return inner.Executor.BuildAsync(context, cancellationToken);
        }

        public ValueTask ReleaseAsync(IResourceStage stage, IResourceRuntime runtime, object resource)
        {
            Released.Enqueue(resource);
            return inner.Executor.ReleaseAsync(stage, runtime, resource);
        }

        internal void InvalidateAndAdvance()
        {
            Snapshot = new(Snapshot.Version + 1, true, Snapshot.Version);
            _changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private sealed record LeafValue(IResourceRuntime Runtime, ulong Version);

    private sealed record ParentValue(IResourceRuntime Runtime, LeafValue Child);

    private sealed class LeafStage : IResourceSourceStage<LeafValue>
    {
        public ValueTask<LeafValue> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            ulong version = 0;
            if (context.Runtime is IResourceRuntimeDependency dependency)
            {
                version = dependency.Snapshot.Version;
                context.TrackRuntimeDependency(dependency.Id, version, providerIdentity: dependency.Identity);
            }

            return ValueTask.FromResult(new LeafValue(context.Runtime, version));
        }

        public ValueTask ReleaseAsync(LeafValue resource) => ValueTask.CompletedTask;
    }

    private sealed record DefaultValue(IResourceRuntime Runtime);

    private sealed class DefaultStage : IResourceSourceStage<DefaultValue>
    {
        public ValueTask<DefaultValue> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
            => ValueTask.FromResult(new DefaultValue(context.Runtime));

        public ValueTask ReleaseAsync(DefaultValue resource) => ValueTask.CompletedTask;
    }

    private sealed class ParentStage : IResourceSourceStage<ParentValue>
    {
        public async ValueTask<ParentValue> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            LeafValue child = await context.RequireAsync(new ResourceKey<LeafValue>(context.Address), cancellationToken: cancellationToken);
            return new(context.Runtime, child);
        }

        public ValueTask ReleaseAsync(ParentValue resource) => ValueTask.CompletedTask;
    }

    private sealed class UnusedSource : IResourceSource
    {
        public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default) => ValueTask.FromResult<string?>(null);
    }
}
