using Lumyte.UI.Application;
using Lumyte.UI.Application.Desktop.Benchmark.HostCompletedFrame;
using Xunit;
using Xunit.Abstractions;

namespace Lumyte.UI.Benchmark.Tests;

/// <summary>Validates exact completion joins independently of graphics and gates genuine native presentation coverage.</summary>
/// <param name="output">The xUnit output captured in retained TRX proof artifacts.</param>
public sealed partial class DesktopApplicationBenchmarkTests(ITestOutputHelper output)
{
    /// <summary>Exercises static, local and full actual standard desktop frames with untimed analytic pixels and orderly stop.</summary>
    /// <param name="count">The approved visible rectangle count.</param>
    /// <returns>The explicitly opted-in native functional validation, never a performance run.</returns>
    [Trait("Execution", "Gpu")]
    [OwnedDesktopTheory]
    [InlineData(100)]
    [InlineData(1000)]
    public async Task StandardDesktopCompletesActualMutatedFramesAsync(int count)
    {
        await using var fixture = new DesktopFrameFixture(count);
        try
        {
            await fixture.StartAsync();
        }
        catch (Exception error)
        {
            output.WriteLine($"RectangleCount={count}; startup exception: {error}; original host failure: {fixture.Failure}");
            throw;
        }

        output.WriteLine(fixture.AdapterIdentity);
        output.WriteLine($"Actual target={fixture.PixelWidth}x{fixture.PixelHeight}; requested=320x400; scale=1.");
        long first = await fixture.CompleteAsync(0);
        long local = await fixture.CompleteAsync(1);
        Assert.True(local > first);
        await fixture.VerifyPixelsAsync();
        long full = await fixture.CompleteAsync(count);
        Assert.True(full > local);
        await fixture.VerifyPixelsAsync();
        long layout = await fixture.CompleteAsync(0, localLayout: true);
        Assert.True(layout > full);
        output.WriteLine($"RectangleCount={count}; successful matching frames: static={first}, localPaint={local}, fullDirty={full}, localLayout={layout}.");
        await fixture.VerifyPixelsAsync();
        await fixture.DisposeAsync();
        Assert.Equal(UiApplicationState.Stopped, fixture.State);
    }
}
