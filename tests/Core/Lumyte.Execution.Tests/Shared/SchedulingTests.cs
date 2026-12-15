namespace Lumyte.Execution.Tests;

/// <summary>Checks worker admission and completion accounting under concurrent execution.</summary>
public sealed partial class SchedulingTests
{
    private sealed class CpuModule(ManualResetEventSlim release) : IExecutionModule, ICommandHandler<int, int>
    {
        public string Name => "Cpu";

        internal TaskCompletionSource FirstStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal WorkKey<int, int> Work { get; private set; }

        public void Declare(ModuleBuilder builder)
            => Work = builder.Command<int, int, CpuModule>("Execute", this, new WorkOptions { Target = WorkTarget.Cpu });

        public void Configure(ExecutionPlanBuilder builder, OwnerPlacement placement)
        {
        }

        public ValueTask StartAsync(ModuleContext context, CancellationToken token) => ValueTask.CompletedTask;

        public ValueTask StopAsync(ModuleContext context) => ValueTask.CompletedTask;

        public int Execute(in int command, in WorkContext context)
        {
            if (command == 1)
            {
                FirstStarted.SetResult();
                if (!release.Wait(TimeSpan.FromSeconds(60)))
                {
                    throw new TimeoutException("The running CPU command was not released.");
                }
            }

            return command;
        }
    }
}
