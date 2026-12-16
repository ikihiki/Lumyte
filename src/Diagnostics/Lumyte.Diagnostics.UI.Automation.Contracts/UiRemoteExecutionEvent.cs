namespace Lumyte.Diagnostics.UI.Automation.Contracts;

/// <summary>A bounded sanitized observation of an actual dispatch or completed verification.</summary>
/// <param name="Sequence">The job-local event sequence.</param>
/// <param name="Kind">pointer, key, fill or verification.</param>
/// <param name="Phase">The actual transition or outcome.</param>
/// <param name="Key">A safe control-key name or Redacted; never a printable key.</param>
/// <param name="Modifiers">Canonical modifier flags, without input values.</param>
/// <param name="Position">The actual dispatched surface-local pointer point.</param>
/// <param name="Target">Geometry copied immediately before actual input.</param>
public sealed record UiRemoteExecutionEvent(long Sequence, string Kind, string Phase, string Key, string Modifiers, UiRemotePoint? Position, UiRemoteExecutionTarget? Target);
