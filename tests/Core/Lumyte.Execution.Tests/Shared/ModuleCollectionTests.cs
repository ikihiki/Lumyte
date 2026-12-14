using Xunit;

namespace Lumyte.Execution.Tests;

/// <summary>Checks module identities, enumeration, dependency ordering, and atomic endpoint preparation.</summary>
public sealed partial class ModuleCollectionTests
{
    private static void RunQuiescingStartupContext()
    {
        var module = new PendingStartupModule();
        var runtime = new ExecutionRuntime([module]);
        runtime.PrepareOnCurrentHost(OwnerPlacement.Host, CpuExecutionMode.Cooperative, 1, new ExecutionOptions());
        Task startup = runtime.StartAsync().AsTask();
        Task stop = runtime.StopAsync().AsTask();
        Assert.False(stop.IsCompleted);
        module.External.TrySetResult();
        bool PumpWhileAwaitingStop()
        {
            runtime.PumpHostLifecycle(8, TimeSpan.FromMilliseconds(2));
            runtime.PumpJobs(8, TimeSpan.FromMilliseconds(2));
            return stop.IsCompleted;
        }

        // Shared CI runners may delay asynchronous continuations while other test assemblies compile.
        // This is a lifecycle correctness test, not a five-second shutdown latency requirement.
        Assert.True(
            SpinWait.SpinUntil(PumpWhileAwaitingStop, TimeSpan.FromSeconds(30)),
            $"Shutdown timed out: runtime={runtime.Status}, startup={startup.Status}, stop={stop.Status}, cleaned={module.Cleaned}.");
        CompletedResult.Read(stop);
        Assert.True(module.Cleaned);
        Assert.Throws<OperationCanceledException>(() => CompletedResult.Read(startup));
    }

    private readonly struct IdentityHandler : ICommandHandler<int, int>
    {
        public int Execute(in int command, in WorkContext context) => command;
    }

    private sealed class PendingStartupModule : IExecutionModule, ICommandHandler<int, int>
    {
        private WorkKey<int, int> _cleanup;

        public string Name => "Pending";

        internal TaskCompletionSource External { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal bool Cleaned { get; private set; }

        public void Declare(ModuleBuilder builder) => _cleanup = builder.Command<int, int, PendingStartupModule>("Cleanup", this, new WorkOptions { Target = WorkTarget.Cpu, Admission = WorkAdmission.Cleanup });

        public void Configure(ExecutionPlanBuilder builder, OwnerPlacement placement)
        {
        }

        public async ValueTask StartAsync(ModuleContext context, CancellationToken token)
        {
            await External.Task.ConfigureAwait(false);
            await context.ExecuteAsync(_cleanup, 1).ConfigureAwait(false);
        }

        public ValueTask StopAsync(ModuleContext context) => ValueTask.CompletedTask;

        public int Execute(in int command, in WorkContext context)
        {
            context.VerifyAccess();
            Cleaned = true;
            return command;
        }
    }

    private abstract class ProbeModule(List<string> events) : IExecutionModule
    {
        public string Name => GetType().Name;

        public virtual void Declare(ModuleBuilder builder)
        {
        }

        public void Configure(ExecutionPlanBuilder builder, OwnerPlacement placement)
        {
        }

        public ValueTask StartAsync(ModuleContext context, CancellationToken token)
        {
            events.Add(Name);
            return ValueTask.CompletedTask;
        }

        public ValueTask StopAsync(ModuleContext context)
        {
            events.Add("-" + Name);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class Dependency(List<string> events) : ProbeModule(events);

    private sealed class Dependent(List<string> events) : ProbeModule(events)
    {
        public override void Declare(ModuleBuilder builder) => builder.DependsOn<Dependency>();
    }

    private sealed class CyclicA(List<string> events) : ProbeModule(events)
    {
        public override void Declare(ModuleBuilder builder) => builder.DependsOn<CyclicB>();
    }

    private sealed class CyclicB(List<string> events) : ProbeModule(events)
    {
        public override void Declare(ModuleBuilder builder) => builder.DependsOn<CyclicA>();
    }

    private sealed class PortModule(CommandPort<int, int> first, CommandPort<int, int>? second) : IExecutionModule
    {
        public string Name => "Ports";

        public void Declare(ModuleBuilder builder)
        {
            builder.Command<int, int, IdentityHandler>("First", default, new WorkOptions { Target = WorkTarget.Cpu }, first);
            if (second is not null)
            {
                builder.Command<int, int, IdentityHandler>("Second", default, new WorkOptions { Target = WorkTarget.Cpu }, second);
            }
        }

        public void Configure(ExecutionPlanBuilder builder, OwnerPlacement placement)
        {
        }

        public ValueTask StartAsync(ModuleContext context, CancellationToken token) => ValueTask.CompletedTask;

        public ValueTask StopAsync(ModuleContext context) => ValueTask.CompletedTask;
    }
}
