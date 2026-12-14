using System.Numerics;
using Lumyte.UI;
using Lumyte.UI.Automation;

namespace Lumyte.Diagnostics.UI.Automation.Tests;

/// <summary>Checks a staged child cannot gain permissions denied by its parent.</summary>
public sealed partial class ReplacementTests
{
    private sealed class Host(UiSurface surface) : IUiAutomationHost, IUiAutomationRoutingHost
    {
        public TimeProvider TimeProvider => TimeProvider.System;

        public ValueTask<T> RunOnUiThreadAsync<T>(Func<UiSurface, T> action, CancellationToken cancellationToken = default) => new(action(surface));

        public ValueTask NextFrameAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

        public ValueTask<IUiAutomationInputLease> AcquireInputAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public UiPointerProbe ProbePointer(UiSurface source, Vector2 position) => source.ProbePointer(position);

        public bool CanReceiveKeys(UiSurface source) => true;

        public bool Dispatch(UiSurface source, UiInput input) => source.Dispatch(input);
    }
}
