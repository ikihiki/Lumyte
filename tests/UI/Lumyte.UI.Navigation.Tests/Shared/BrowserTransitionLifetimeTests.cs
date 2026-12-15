using Lumyte.UI.Windowing;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

namespace Lumyte.UI.Navigation.Tests;

/// <summary>Checks scope retention at the visual boundary without any browser or graphics backend.</summary>
public sealed partial class BrowserTransitionLifetimeTests
{
    private sealed class Host : IUiNavigationHost, IUiDispatcher
    {
        public UiWindowId Window => default;

        public IUiDispatcher Dispatcher => this;

        public Change Current { get; private set; } = null!;

        public Guid? CaptureInputOperation() => null;

        public IUiNavigationViewChange BeginChange(Guid activationId) => Current = new();

        public bool CheckAccess() => true;

        public ValueTask InvokeAsync(Action action, CancellationToken cancellationToken = default)
        {
            action();
            return ValueTask.CompletedTask;
        }

        public ValueTask<T> InvokeAsync<T>(Func<T> action, CancellationToken cancellationToken = default) => ValueTask.FromResult(action());
    }

    private sealed class Change : IUiNavigationViewChange, IUiNavigationVisualChange
    {
        private readonly TaskCompletionSource<UiVisualTransitionResult> _visual = new();

        public void Complete(bool skipped = false) => _visual.SetResult(skipped ? new(UiVisualTransitionStatus.Skipped, "skipped-by-request") : new(UiVisualTransitionStatus.Completed, "completed"));

        public ValueTask PrepareAsync(Widget root, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask QuiesceAsync(Guid? originatingInputOperation, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public bool TryValidateCommit(out string code)
        {
            code = string.Empty;
            return true;
        }

        public void Commit(UiNavigationPublication publication)
        {
        }

        public ValueTask DrainRetiredAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask ReleaseRetiredAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask DrainCandidateAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask RunPageCleanupAsync(Func<CancellationToken, ValueTask> cleanup, CancellationToken cancellationToken) => cleanup(cancellationToken);

        public ValueTask DiscardAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        public ValueTask PrepareVisualsAsync(UiPageTransitions? transitions, Func<bool> skipRequested, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask<UiVisualTransitionResult> RunVisualsAsync() => new(_visual.Task);

        public void StopVisuals() => _visual.TrySetResult(new(UiVisualTransitionStatus.Skipped, "stopped"));
    }
}
