using Lumyte.Diagnostics.Sample;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Lumyte.Diagnostics.Tests;

/// <summary>Tests real generated operations, scoped sharing, validation and lifecycle.</summary>
public sealed partial class OperationTests
{
    /// <summary>Checks owner-thread execution and contributor lifetime validation.</summary>
    [Trait("Execution", "Integration")]
    [Fact]
    public void OwnershipAndLifetimeAreExplicit()
    {
        using ServiceProvider services = Build();
        using IServiceScope game = services.CreateScope();
        IDiagnosticPump<BeforeInputProcessing> pump = game.ServiceProvider.GetRequiredService<IDiagnosticPump<BeforeInputProcessing>>();
        pump.Activate();
        Exception? failure = null;
        var thread = new Thread(() => failure = Record.Exception(() => pump.Pump(default, new(TimeSpan.FromSeconds(1), 1))));
        thread.Start();
        thread.Join();
        Assert.IsType<InvalidOperationException>(failure);
        var wrong = new ServiceCollection();
        wrong.AddDiagnosticExecutionPoint<BeforeInputProcessing>("input");
        wrong.AddSingleton<InputDiagnostics>();
        Assert.Throws<ArgumentException>(() => wrong.AddDiagnosticSubsystem<InputDiagnostics, BeforeInputProcessing>(new("input", "Input", 1)));
        pump.Deactivate();
    }
}
