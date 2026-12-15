namespace Lumyte.Execution.Tests;

/// <summary>Checks notifications racing with dedicated thread shutdown.</summary>
public sealed partial class ShutdownTests
{
    private sealed class GateModule : IExecutionModule
    {
        private readonly OwnerKey[] _owners = new OwnerKey[8];
        private GateKey _gate;

        public string Name => "Gate";

        internal GateControl? Control { get; private set; }

        public void Declare(ModuleBuilder builder)
        {
            _gate = builder.Gate("Ready");
            for (int i = 0; i < _owners.Length; i++)
            {
                _owners[i] = builder.Owner($"Owner{i}", OwnerRequirement.FixedThread);
            }
        }

        public void Configure(ExecutionPlanBuilder builder, OwnerPlacement placement)
        {
            for (int i = 0; i < _owners.Length; i++)
            {
                builder.BindDedicated(_owners[i], builder.DedicatedThread($"Thread{i}"));
            }
        }

        public ValueTask StartAsync(ModuleContext context, CancellationToken token)
        {
            Control = context.GetGate(_gate);
            return ValueTask.CompletedTask;
        }

        public ValueTask StopAsync(ModuleContext context) => ValueTask.CompletedTask;
    }
}
