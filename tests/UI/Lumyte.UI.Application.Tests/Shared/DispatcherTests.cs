namespace Lumyte.UI.Application.Tests;

/// <summary>Checks queue cancellation and capacity at real cross-thread boundaries.</summary>
public sealed partial class DispatcherTests
{
    private static async Task RunningAsync(UiApplication app)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (app.State != UiApplicationState.Running)
        {
            if (app.Completion.IsCompleted)
            {
                await app.Completion;
            }

            await Task.Delay(1, timeout.Token);
        }
    }
}
