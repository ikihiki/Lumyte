using Lumyte.Resources.Execution;
using Xunit;

namespace Lumyte.Resources.Tests;

/// <summary>Verifies value outputs preserve generation ownership.</summary>
public sealed partial class ResourceValueTypeTests
{
    private readonly record struct InputValue(InputOwner Owner);

    private readonly record struct OutputValue(OutputOwner Owner);

    private sealed class InputOwner
    {
        internal int Number => 42;
    }

    private sealed class OutputOwner(InputOwner input)
    {
        internal InputOwner Input { get; } = input;

        internal int ReleaseAttempts { get; set; }
    }

    private sealed class TestState
    {
        internal int InputBuilds { get; set; }

        internal int OutputBuilds { get; set; }

        internal bool FailOutputRelease { get; set; }

        internal List<string> Releases { get; } = [];
    }

    private sealed class InputStage(TestState state) : IResourceSourceStage<InputValue, ResourceRuntime>
    {
        public async ValueTask<InputValue> BuildAsync(ResourceRuntime runtime, ResourceBuildContext context, CancellationToken cancellationToken)
        {
            Assert.Same(runtime, context.Runtime);
            state.InputBuilds++;
            await Task.Yield();
            return new(new());
        }

        public ValueTask ReleaseAsync(InputValue resource, ResourceRuntime runtime)
        {
            Assert.Equal(42, resource.Owner.Number);
            state.Releases.Add("input");
            return ValueTask.CompletedTask;
        }
    }

    private sealed class OutputStage(TestState state) : IResourceTransform<InputValue, OutputValue, ResourceRuntime>
    {
        public ResourceDependencyLifetime InputLifetime => ResourceDependencyLifetime.Resident;

        public ResourceAddress GetInput(ResourceAddress output) => output;

        public ValueTask<OutputValue> BuildAsync(InputValue input, ResourceRuntime runtime, ResourceBuildContext context, CancellationToken cancellationToken)
        {
            Assert.Same(runtime, context.Runtime);
            state.OutputBuilds++;
            return ValueTask.FromResult(new OutputValue(new(input.Owner)));
        }

        public ValueTask ReleaseAsync(OutputValue resource, ResourceRuntime runtime)
        {
            resource.Owner.ReleaseAttempts++;
            if (state.FailOutputRelease)
            {
                state.FailOutputRelease = false;
                state.Releases.Add("output failed");
                throw new IOException("Release must be retried.");
            }

            state.Releases.Add("output");
            return ValueTask.CompletedTask;
        }
    }

    private sealed class ScalarStage : IResourceSourceStage<int>
    {
        internal int Releases { get; private set; }

        public ValueTask<int> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
            => ValueTask.FromResult(0);

        public ValueTask ReleaseAsync(int resource)
        {
            Assert.Equal(0, resource);
            Releases++;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class InvalidStage(Type output, Type? input = null) : IResourceStage
    {
        public Type OutputType => output;

        public Type? InputType => input;

        public ValueTask<object> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public ValueTask ReleaseAsync(object resource) => throw new NotSupportedException();
    }

    private sealed class InlineRuntime : IResourceRuntime, IResourceExecutor
    {
        public IResourceExecutor Executor => this;

        public ValueTask BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
            => context.ExecuteAsync(cancellationToken);

        public ValueTask ReleaseAsync(IResourceStage stage, IResourceRuntime runtime, object resource)
            => stage.ReleaseAsync(resource, runtime);
    }

    private sealed class UnusedSource : IResourceSource
    {
        public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default)
            => ValueTask.FromResult<string?>(null);
    }
}
