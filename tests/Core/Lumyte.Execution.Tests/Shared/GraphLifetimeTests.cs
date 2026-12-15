using System.Diagnostics;
using Xunit;

namespace Lumyte.Execution.Tests;

/// <summary>Checks graph lifetime accounting independently of workers and retained results.</summary>
public sealed partial class GraphLifetimeTests
{
    private static void PumpUntil(ExecutionRuntime runtime, GraphModule module, Func<bool> done)
    {
        long start = Stopwatch.GetTimestamp();
        while (!done())
        {
            Assert.InRange(runtime.PumpHostLifecycle(1, TimeSpan.FromSeconds(1)), 0, 1);
            Assert.InRange(runtime.PumpJobs(1, TimeSpan.FromSeconds(1)), 0, 1);
            Assert.InRange(runtime.RunHostPhase(module.Phase, 1, TimeSpan.FromSeconds(1)), 0, 1);
            if (Stopwatch.GetElapsedTime(start) > TimeSpan.FromSeconds(30))
            {
                throw new TimeoutException("Graph lifetime did not complete within the host pump budget.");
            }

            Thread.Yield();
        }
    }

    private sealed class BlockingRangeModule(ManualResetEventSlim release) : IExecutionModule, IRangeWorkHandler<int>
    {
        private OwnerKey _owner;
        private int _cpuExecutions;
        private int _ownerExecutions;

        public string Name => "BlockingRange";

        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal TaskCompletionSource OtherChunkFinished { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal TaskCompletionSource Stopped { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal WorkKey<int, Unit> OwnerWork { get; private set; }

        internal WorkKey<int, Unit> CpuWork { get; private set; }

        internal RangeWorkKey<int> Range { get; private set; }

        internal int CpuExecutions => Volatile.Read(ref _cpuExecutions);

        internal int OwnerExecutions => Volatile.Read(ref _ownerExecutions);

        public void Declare(ModuleBuilder builder)
        {
            _owner = builder.Owner("Owner", OwnerRequirement.FixedThread);
            OrderGroupKey group = builder.OrderGroup("OwnerGroup", _owner);
            GateKey gate = builder.Gate("Closed");
            OwnerWork = builder.Command<int, Unit, Handler>("OwnerCommand", new Handler(this, true), new WorkOptions { Target = WorkTarget.On(_owner), OrderGroup = group, RequiredGates = new GateKey[] { gate } });
            CpuWork = builder.Command<int, Unit, Handler>("Cpu", new Handler(this, false), new WorkOptions { Target = WorkTarget.Cpu });
            Range = builder.Range<int, BlockingRangeModule>("Range", this);
        }

        public void Configure(ExecutionPlanBuilder builder, OwnerPlacement placement)
            => builder.BindDedicated(_owner, builder.DedicatedThread("Owner"));

        public ValueTask StartAsync(ModuleContext context, CancellationToken token) => ValueTask.CompletedTask;

        public ValueTask StopAsync(ModuleContext context)
        {
            Stopped.SetResult();
            return ValueTask.CompletedTask;
        }

        public int GetLength(in int context) => 2;

        public void Execute(in int context, int first, int endExclusive)
        {
            if (first == 0)
            {
                Started.SetResult();
                if (!release.Wait(TimeSpan.FromSeconds(60)))
                {
                    throw new TimeoutException("The running range handler was not released.");
                }
            }
            else
            {
                OtherChunkFinished.SetResult();
            }
        }

        private readonly struct Handler(BlockingRangeModule module, bool owner) : ICommandHandler<int, Unit>
        {
            public Unit Execute(in int command, in WorkContext context)
            {
                context.VerifyAccess();
                if (owner)
                {
                    Interlocked.Increment(ref module._ownerExecutions);
                }
                else
                {
                    Interlocked.Increment(ref module._cpuExecutions);
                }

                return default;
            }
        }
    }
}
