namespace Lumyte.UI.Automation;

/// <summary>Receives an immutable resolved target without changing query semantics; callbacks may run outside the UI owner.</summary>
public interface IUiAutomationTargetObserver
{
    /// <summary>Observes detached target data or its absence; never access the live UI from this callback.</summary>
    /// <param name="snapshot">The actual snapshot used by the locator.</param>
    /// <param name="node">The unique target, or null when absent.</param>
    void ObserveTarget(UiAutomationSnapshot snapshot, UiAutomationNode? node);
}
