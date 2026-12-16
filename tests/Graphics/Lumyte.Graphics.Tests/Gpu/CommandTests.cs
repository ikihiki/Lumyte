using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Samples;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks GPU command execution on native devices through common sample APIs.</summary>
public sealed partial class CommandTests
{
    /// <summary>Checks the selected backend's buffer and texture copies, clear and submission lifecycle.</summary>
    /// <returns>The asynchronous validation.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractCommandsCopyAndClearAsync()
    {
        using IDisposable deviceOwner = GpuContractDevice.Create(out IGraphicDevice device);
        Assert.Contains("Command checks passed", await CommandExercise.RunAsync(device));
    }
}
