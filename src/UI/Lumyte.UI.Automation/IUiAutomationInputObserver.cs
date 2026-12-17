namespace Lumyte.UI.Automation;

/// <summary>Observes actual automation dispatch even when the host owns native routing leases.</summary>
public interface IUiAutomationInputObserver
{
    /// <summary>Observes immediately before dispatch and after a successful dispatch return, on the UI owner.</summary>
    /// <param name="surface">The actual input surface.</param>
    /// <param name="input">The actual normal input; observers must not retain text or printable key values.</param>
    /// <param name="dispatched">False before delivery; true only after Dispatch returned.</param>
    void ObserveInput(UiSurface surface, UiInput input, bool dispatched);
}
