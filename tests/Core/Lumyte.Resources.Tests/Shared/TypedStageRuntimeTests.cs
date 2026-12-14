using Lumyte.Resources.Execution;
using Xunit;

namespace Lumyte.Resources.Tests;

/// <summary>Verifies typed runtime delivery and construction-time environment validation.</summary>
public sealed partial class TypedStageRuntimeTests
{
    /// <summary>Declares the test stage environment and observed dispatch counts.</summary>
    private interface IEnvironment : IResourceRuntime
    {
        /// <summary>Gets the number of dispatched builds.</summary>
        int Builds { get; }

        /// <summary>Gets the number of dispatched releases.</summary>
        int Releases { get; }
    }

    private sealed class EnvironmentRuntime(IResourceRuntime inner) : IEnvironment, IResourceExecutor
    {
        public int Builds { get; private set; }

        public int Releases { get; private set; }

        public IResourceExecutor Executor => this;

        public bool ShouldYield => inner.Executor.ShouldYield;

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

    private sealed record Leaf(IEnvironment Runtime);

    private sealed record Parent(IEnvironment Runtime, Leaf Input);

    private sealed record DefaultValue(ResourceRuntime Runtime);

    private sealed class SourceStage : IResourceSourceStage<Leaf, IEnvironment>
    {
        internal bool Called { get; private set; }

        public async ValueTask<Leaf> BuildAsync(IEnvironment runtime, ResourceBuildContext context, CancellationToken cancellationToken)
        {
            Called = true;
            Assert.Same(runtime, context.Runtime);
            await Task.Yield();
            Assert.NotNull(SynchronizationContext.Current);
            return new(runtime);
        }

        public ValueTask ReleaseAsync(Leaf resource, IEnvironment runtime)
        {
            Assert.Same(resource.Runtime, runtime);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class TransformStage : IResourceTransform<Leaf, Parent, IEnvironment>
    {
        public ResourceDependencyLifetime InputLifetime => ResourceDependencyLifetime.Build;

        public ResourceAddress GetInput(ResourceAddress output) => output;

        public async ValueTask<Parent> BuildAsync(Leaf input, IEnvironment runtime, ResourceBuildContext context, CancellationToken cancellationToken)
        {
            Assert.Same(runtime, context.Runtime);
            await Task.Yield();
            Assert.NotNull(SynchronizationContext.Current);
            return new(runtime, input);
        }

        public ValueTask ReleaseAsync(Parent resource, IEnvironment runtime)
        {
            Assert.Same(resource.Runtime, runtime);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class DefaultStage : IResourceSourceStage<DefaultValue, ResourceRuntime>
    {
        public ValueTask<DefaultValue> BuildAsync(ResourceRuntime runtime, ResourceBuildContext context, CancellationToken cancellationToken)
            => ValueTask.FromResult(new DefaultValue(runtime));

        public ValueTask ReleaseAsync(DefaultValue resource, ResourceRuntime runtime)
        {
            Assert.Same(resource.Runtime, runtime);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class UnusedSource : IResourceSource
    {
        public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default) => ValueTask.FromResult<string?>(null);
    }
}
