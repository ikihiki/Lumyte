using Lumyte.Graphics.Abstractions;
using Lumyte.UI.Application.Desktop.Benchmark.BackendCpu;
using Xunit;
using Xunit.Abstractions;

namespace Lumyte.UI.Benchmark.Tests;

/// <summary>Separates native CPU command discard from untimed actual GPU correctness validation.</summary>
/// <param name="output">The retained functional proof output.</param>
public sealed partial class NativeUiCpuTests(ITestOutputHelper output)
{
    /// <summary>Checks warm reuse, fresh renderer recording, native unsubmitted disposal, slot release and full analytic GPU pixels.</summary>
    /// <returns>The bounded hardware functional proof; no timing campaign is performed.</returns>
    [Trait("Execution", "Gpu")]
    [NativeCpuGpuFact]
    public async Task NativeCpuDiscardAndEquivalentHardwarePixelsAsync()
    {
        using var fixture = new NativeUiRecordingFixture();
        await fixture.StartAsync();
        output.WriteLine(fixture.AdapterIdentity);
        int validated = fixture.ValidationSubmissions;
        long reused = fixture.WarmStatistics.ReusedRuns;
        Assert.Equal(2, validated);
        for (int iteration = 0; iteration < 4; iteration++)
        {
            Assert.Equal(CommandBufferState.Disposed, await fixture.WarmRecordAsync());
            Assert.Equal(CommandBufferState.Disposed, await fixture.ColdRendererRecordAsync());
            Assert.Equal(0, fixture.WarmStatistics.ActiveFrames);
            Assert.Equal(validated, fixture.ValidationSubmissions);
        }

        Assert.True(fixture.WarmStatistics.ReusedRuns > reused);
        await fixture.ValidatePixelsAsync();
        Assert.Equal(validated + 2, fixture.ValidationSubmissions);
        Assert.Equal(0, fixture.WarmStatistics.ActiveFrames);
        output.WriteLine($"Supported small-scene profile: 100 UI rectangles; target=128x128; warm/cold discarded native recordings=4 each; explicit validation submissions={fixture.ValidationSubmissions}; active retained frames=0; every warm/cold GPU pixel matched analytic expected output.");
    }
}
