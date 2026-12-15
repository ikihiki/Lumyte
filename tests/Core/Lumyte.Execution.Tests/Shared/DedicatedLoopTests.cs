using System.Collections.Concurrent;

namespace Lumyte.Execution.Tests;

/// <summary>Checks control progress and update fairness on physical owner threads.</summary>
public sealed partial class DedicatedLoopTests
{
    private sealed class Fixture : IDisposable
    {
        internal Fixture(ThreadLoopOptions options, bool gated = false)
        {
            Module = new(options, gated);
            Runtime = new([Module]);
            Runtime.PrepareOnCurrentHost(OwnerPlacement.Dedicated, CpuExecutionMode.Cooperative, 1, new ExecutionOptions());
        }

        internal LoopModule Module { get; }

        internal ExecutionRuntime Runtime { get; }

        public void Dispose()
        {
            try
            {
                Runtime.StopAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
            }
            finally
            {
                Module.Updated.Dispose();
            }
        }

        internal void Start() => Wait(Runtime.StartAsync().AsTask());

        internal void Wait(Task task, TimeSpan? timeout = null)
            => task.WaitAsync(timeout ?? TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();

        internal TResult Wait<TResult>(Task<TResult> task, TimeSpan? timeout = null)
            => task.WaitAsync(timeout ?? TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
    }

    private sealed class LoopModule(ThreadLoopOptions options, bool gated) : IExecutionModule
    {
        private OwnerKey _owner;
        private UpdateKey _update;
        private GateKey _gate;
        private int _updates;

        public string Name => "Loop";

        internal CommandPort<int, int> Port { get; } = new();

        internal CommandPort<int, int> Probe { get; } = new();

        internal ConcurrentQueue<(int Command, int Updates)> Executed { get; } = new();

        internal ManualResetEventSlim Updated { get; } = new();

        internal GateControl? Gate { get; private set; }

        internal Action<int>? BeforeExecute { get; set; }

        public void Declare(ModuleBuilder builder)
        {
            _owner = builder.Owner("Device", OwnerRequirement.FixedThread);
            OrderGroupKey group = builder.OrderGroup("Control", _owner);
            OrderGroupKey probe = builder.OrderGroup("ProbeGroup", _owner);
            builder.Command<int, int, ProbeHandler>("Probe", default, new WorkOptions { Target = WorkTarget.On(_owner), OrderGroup = probe }, Probe);
            _gate = builder.Gate("Ready");
            builder.Command<int, int, Handler>("Command", new Handler(this), new WorkOptions { Target = WorkTarget.On(_owner), OrderGroup = group, RequiredGates = new GateKey[] { _gate } }, Port);
            _update = builder.Update("Update", _owner, new UpdateHandler(this), new GateKey[] { _gate });
        }

        public void Configure(ExecutionPlanBuilder builder, OwnerPlacement placement)
        {
            builder.BindDedicated(_owner, builder.DedicatedThread("Owner"));
            builder.DrivePeriodic(_update, options);
        }

        public ValueTask StartAsync(ModuleContext context, CancellationToken token)
        {
            Gate = context.GetGate(_gate);
            if (!gated)
            {
                Gate.Open();
            }

            return ValueTask.CompletedTask;
        }

        public ValueTask StopAsync(ModuleContext context) => ValueTask.CompletedTask;

        private readonly struct Handler(LoopModule module) : ICommandHandler<int, int>
        {
            public int Execute(in int command, in WorkContext context)
            {
                context.VerifyAccess();
                module.BeforeExecute?.Invoke(command);
                module.Executed.Enqueue((command, Volatile.Read(ref module._updates)));
                return command;
            }
        }

        private readonly struct ProbeHandler : ICommandHandler<int, int>
        {
            public int Execute(in int command, in WorkContext context)
            {
                context.VerifyAccess();
                return command;
            }
        }

        private readonly struct UpdateHandler(LoopModule module) : IUpdateHandler
        {
            public void Update(in UpdateTick tick, in WorkContext context)
            {
                context.VerifyAccess();
                Interlocked.Increment(ref module._updates);
                module.Updated.Set();
            }
        }
    }
}
