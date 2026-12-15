using System.Runtime.CompilerServices;
using Lumyte.Memory;

namespace Lumyte.Resources.Tests;

/// <summary>Checks transient ownership and publication guarantees while reclamation is batched.</summary>
public sealed partial class ResourcePerformanceLifetimeTests
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static RetentionProbe CreateRetentionProbe(int scenario)
    {
        RetentionState state = new();
        MemoryManager memory = new();
        IResourceStage[] stages = scenario == 1
            ? [new RetentionRootStage(scenario, state), new RetentionInputStage()]
            : [new RetentionRootStage(scenario, state)];
        ResourceManager manager = new("retention", new PayloadSource(state), stages, memory, new InlineRuntime());
        ResourceReference<Root> reference = manager.RetainAsync(new ResourceKey<Root>("asset")).GetAwaiter().GetResult();
        int trimmed = manager.TrimAsync().GetAwaiter().GetResult();
        return new(manager, memory, reference, state, trimmed);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool IsAliveAfterCollection(WeakReference<byte[]> reference)
    {
        for (int index = 0; index < 3; index++)
        {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true, true);
            GC.WaitForPendingFinalizers();
        }

        return reference.TryGetTarget(out _);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RegisterPayloadCleanup(ResourceBuildContext context, RetentionState state, bool disposable)
    {
        byte[] payload = state.CreatePayload();
        if (disposable)
        {
            context.RegisterCleanup(new PayloadDisposable(payload, state));
        }
        else
        {
            context.RegisterCleanup(() =>
            {
                state.CleanupCalls++;
                GC.KeepAlive(payload);
                return ValueTask.CompletedTask;
            });
        }
    }

    private sealed class Root;

    private sealed class Input;

    private sealed class RetentionState
    {
        internal WeakReference<byte[]>? Payload { get; private set; }

        internal int SnapshotDisposals { get; set; }

        internal int CleanupCalls { get; set; }

        internal int RootReleases { get; set; }

        internal byte[] CreatePayload()
        {
            byte[] payload = new byte[1024 * 1024];
            payload[0] = 1;
            Payload = new(payload);
            return payload;
        }
    }

    private sealed class RetentionProbe(ResourceManager manager, MemoryManager memory, ResourceReference<Root> reference, RetentionState state, int trimmedInputs) : IDisposable
    {
        internal ResourceReference<Root> Reference { get; } = reference;

        internal RetentionState State { get; } = state;

        internal int TrimmedInputs { get; } = trimmedInputs;

        public void Dispose()
        {
            Reference.Dispose();
            manager.DisposeAsync().GetAwaiter().GetResult();
            memory.DisposeAsync().GetAwaiter().GetResult();
        }
    }

    private sealed class RetentionRootStage(int scenario, RetentionState state) : IResourceSourceStage<Root>
    {
        public async ValueTask<Root> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            if (scenario == 0)
            {
                await context.OpenSourceAsync(context.Address.Id, cancellationToken: cancellationToken);
            }
            else if (scenario == 1)
            {
                await context.RequireAsync(new ResourceKey<Input>(context.Address), ResourceDependencyLifetime.Build, cancellationToken);
            }
            else
            {
                RegisterPayloadCleanup(context, state, scenario == 3);
            }

            return new Root();
        }

        public ValueTask ReleaseAsync(Root resource)
        {
            state.RootReleases++;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class RetentionInputStage : IResourceSourceStage<Input>
    {
        public async ValueTask<Input> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            await context.OpenSourceAsync(context.Address.Id, cancellationToken: cancellationToken);
            return new Input();
        }

        public ValueTask ReleaseAsync(Input resource) => ValueTask.CompletedTask;
    }

    private sealed class PayloadSource(RetentionState state) : IResourceSource
    {
        public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default)
            => ValueTask.FromResult<ResourceSourceSnapshot>(new PayloadSnapshot(id, state.CreatePayload(), state));

        public ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default)
            => ValueTask.FromResult<string?>("1");
    }

    private sealed class PayloadSnapshot(ResourceId id, byte[] payload, RetentionState state) : ResourceSourceSnapshot
    {
        public override ResourceId Id => id;

        public override string Revision => "1";

        public override long? Length => payload.Length;

        public override bool CanReadRange => false;

        public override ValueTask<Stream> OpenReadAsync(long offset = 0, long? length = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public override ValueTask DisposeAsync()
        {
            state.SnapshotDisposals++;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class PayloadDisposable(byte[] payload, RetentionState state) : IDisposable
    {
        public void Dispose()
        {
            state.CleanupCalls++;
            GC.KeepAlive(payload);
        }
    }

    private sealed class LoggedDisposable(List<string> calls, string name, int failures = 0) : IDisposable
    {
        public void Dispose()
        {
            calls.Add(name);
            if (failures > 0)
            {
                failures--;
                throw new IOException("Dispose must be retried.");
            }
        }
    }

    private sealed class InlineRuntime : IResourceRuntime, IResourceExecutor
    {
        public IResourceExecutor Executor => this;

        public ValueTask BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
            => context.ExecuteAsync(cancellationToken);

        public ValueTask ReleaseAsync(IResourceStage stage, IResourceRuntime runtime, object resource)
            => stage.ReleaseAsync(resource, runtime);
    }

    private sealed class Output(string name)
    {
        internal string Name { get; } = name;

        internal int ReleaseCount { get; set; }
    }

    private sealed class Stage(Func<ResourceBuildContext, Output> build, Func<Output, ValueTask>? release = null) : IResourceSourceStage<Output>
    {
        public ValueTask<Output> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
            => ValueTask.FromResult(build(context));

        public async ValueTask ReleaseAsync(Output resource)
        {
            if (release is not null)
            {
                await release(resource);
            }

            resource.ReleaseCount++;
        }
    }

    private sealed class EmptySource : IResourceSource
    {
        public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default)
            => ValueTask.FromResult<string?>(null);
    }
}
