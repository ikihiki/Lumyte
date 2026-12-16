using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Samples;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks logical argument tables and opaque references using common APIs.</summary>
public sealed partial class ArgumentTableTests
{
    /// <summary>Checks the selected backend's registration generations, typed elements and resource lifetime.</summary>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public void ContractArgumentTablesTrackRegistrations()
    {
        using IDisposable deviceOwner = GpuContractDevice.Create(out IGraphicDevice device);
        using IDisposable foreignOwner = GpuContractDevice.Create(out IGraphicDevice foreign);
        Assert.Contains("Argument table checks passed", ArgumentTableExercise.Run(device));
        ArgumentTableExercise.CheckForeignDevice(device, foreign);
    }
}
