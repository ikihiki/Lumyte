using Lumyte.UI;

namespace Lumyte.Diagnostics.UI.Automation.Tests;

/// <summary>Checks owner-pumped admission, permissions, lease cleanup, replay protection and bounded retained artifacts.</summary>
public sealed partial class RuntimeTests
{
    private sealed class Point;

    private sealed class ThrowHost : Lumyte.UI.Automation.IUiAutomationHost
    {
        public TimeProvider TimeProvider => throw new InvalidOperationException();

        public ValueTask<T> RunOnUiThreadAsync<T>(Func<UiSurface, T> action, CancellationToken cancellationToken = default) => throw new InvalidOperationException();

        public ValueTask NextFrameAsync(CancellationToken cancellationToken = default) => throw new InvalidOperationException();

        public ValueTask<Lumyte.UI.Automation.IUiAutomationInputLease> AcquireInputAsync(CancellationToken cancellationToken = default) => throw new InvalidOperationException();
    }
}
