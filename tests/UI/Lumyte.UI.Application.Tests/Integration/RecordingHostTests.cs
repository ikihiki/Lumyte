using Lumyte.Mathematics.Colors;
using Xunit;
using static Lumyte.UI.CoreCompose;

namespace Lumyte.UI.Application.Tests;

/// <summary>Checks the application submits retained snapshots on successive real owner turns.</summary>
public sealed partial class RecordingHostTests
{
    /// <summary>Checks reused fragments still traverse the real application driver submission boundary.</summary>
    /// <returns>The verification.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task StandardHostSubmitsEveryRetainedFrameAsync()
    {
        var driver = new Driver();
        UiApplicationBuilder builder = UiApplication.CreateBuilder().Configure(new() { FrameInterval = TimeSpan.FromMilliseconds(1) });
        builder.UseDriver(() => driver);
        builder.UseRoot(_ => Rectangle(fill: new SRgba<float>(1, 0, 0, 1)));
        await using UiApplication app = builder.Build();
        Task running = app.RunAsync();
        try
        {
            await driver.Reused.Task.WaitAsync(TimeSpan.FromSeconds(15));
        }
        finally
        {
            await app.StopAsync().WaitAsync(TimeSpan.FromSeconds(15));
            await running.WaitAsync(TimeSpan.FromSeconds(15));
        }

        Assert.True(driver.Draws >= 4);
        Assert.True(driver.Reuses >= 3);
    }
}
