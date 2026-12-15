using Xunit;

namespace Lumyte.Graphics.Direct3D12.Tests;

/// <summary>Category-specific test cases.</summary>
public sealed partial class SurfaceReleaseTests
{
    /// <summary>An earlier acquisition wait cannot retire the subsequent presentation or consume its release wait.</summary>
    /// <returns>The window owner's verification.</returns>
    [Trait("Execution", "Gpu")]
    [AgilityFact]
    public Task AcquisitionAndPresentationRetireIndependentlyAsync() => Task.Run(VerifyOnWindowThread);
}
