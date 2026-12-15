using Lumyte.UI.Application;

namespace Lumyte.UI.Navigation.Tests;

/// <summary>Checks independent navigation and teardown in declared hosted windows.</summary>
public sealed partial class WindowTests
{
    private static async Task WaitAsync(UiApplication app, Func<bool> predicate)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (app.State == UiApplicationState.Starting)
        {
            if (app.Completion.IsCompleted)
            {
                await app.Completion;
            }

            await Task.Delay(1, timeout.Token);
        }

        while (!await app.Dispatcher.InvokeAsync(predicate, timeout.Token))
        {
            await Task.Delay(1, timeout.Token);
        }
    }
}
