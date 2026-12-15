using Lumyte.Signals;
using Lumyte.UI.Application.Headless;

namespace Lumyte.UI.Application.Tests;

/// <summary>Exercises actual keyed declarations, routed input and hosted cleanup.</summary>
public sealed partial class WindowTests
{
    private static UiApplicationBuilder Builder() => UiApplication.CreateBuilder().Configure(new() { FrameInterval = TimeSpan.FromMilliseconds(1) }).UseHeadless();

    private static async Task WaitAsync(UiApplication app, Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (app.State == UiApplicationState.Starting)
        {
            if (app.Completion.IsCompleted)
            {
                await app.Completion;
            }

            await Task.Delay(1, timeout.Token);
        }

        while (!await app.Dispatcher.InvokeAsync(condition, timeout.Token))
        {
            if (app.Completion.IsCompleted)
            {
                await app.Completion;
            }

            await Task.Delay(1, timeout.Token);
        }
    }

    private sealed class SnapshotRaceSignal : IReadSignal<bool>
    {
        private readonly Signal<bool> _value = Signal.Create(false);
        private int _peeks;

        public bool Value => _value.Value;

        public bool Peek()
        {
            bool value = _value.Peek();
            if (++_peeks == 2)
            {
                _value.Value = true;
            }

            return value;
        }
    }
}
