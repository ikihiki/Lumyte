using Xunit;

namespace Lumyte.Execution.Tests;

/// <summary>Checks module identities, enumeration, dependency ordering, and atomic endpoint preparation.</summary>
public sealed partial class ModuleCollectionTests
{
    /// <summary>Dependency lifecycle ordering is independent of DI enumeration order.</summary>
    [Fact]
    public void DependenciesStartFirstAndStopLast()
    {
        var events = new List<string>();
        var runtime = new ExecutionRuntime([new Dependent(events), new Dependency(events)]);
        runtime.PrepareOnCurrentHost(OwnerPlacement.Host, CpuExecutionMode.Cooperative, 1, new ExecutionOptions());
        CompletedResult.Read(runtime.StartAsync());
        CompletedResult.Read(runtime.StopAsync());
        Assert.Equal(new[] { "Dependency", "Dependent", "-Dependent", "-Dependency" }, events);
    }

    /// <summary>Missing, cyclic, and duplicate identities are rejected before thread creation.</summary>
    [Fact]
    public void InvalidModuleSetsAreRejectedDuringCollection()
    {
        var events = new List<string>();
        Assert.Throws<ArgumentException>(() => new ExecutionRuntime([new Dependent(events)]));
        Assert.Throws<ArgumentException>(() => new ExecutionRuntime([new Dependency(events), new Dependency(events)]));
        Assert.Throws<ArgumentException>(() => new ExecutionRuntime([new CyclicA(events), new CyclicB(events)]));
    }

    /// <summary>A later conflicting static endpoint cannot partially consume earlier fresh endpoints.</summary>
    [Fact]
    public void PreparationConflictDoesNotPublishOrConsumeFreshEndpoint()
    {
        using var fixture = new ExecutionFixture();
        var fresh = new CommandPort<int, int>();
        var failed = new ExecutionRuntime([new PortModule(fresh, fixture.Module.Port)]);
        Assert.Throws<InvalidOperationException>(() => failed.PrepareOnCurrentHost(OwnerPlacement.Host, CpuExecutionMode.Cooperative, 1, new ExecutionOptions()));
        Assert.Equal(CommandEnqueueStatus.NotRunning, fresh.Enqueue(1, out _, default));
        var recovered = new ExecutionRuntime([new PortModule(fresh, null)]);
        recovered.PrepareOnCurrentHost(OwnerPlacement.Host, CpuExecutionMode.Cooperative, 1, new ExecutionOptions());
        CompletedResult.Read(recovered.StartAsync());
        ValueTask<int> result = fresh.ExecuteAsync(3);
        recovered.PumpJobs(1, TimeSpan.FromSeconds(1));
        Assert.Equal(3, CompletedResult.Read(result));
        CompletedResult.Read(recovered.StopAsync());
    }
}
