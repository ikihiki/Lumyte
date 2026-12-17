namespace Lumyte.UI;

/// <summary>Explicit accepted field relationships. Names and messages are application supplied, never inferred.</summary>
/// <param name="Label">The label identity.</param>
/// <param name="Editor">The associated editor identity.</param>
/// <param name="Validation">The optional validation identity.</param>
/// <param name="IsInvalid">Whether application validation failed.</param>
public sealed record UiFormFieldState(UiAutomationId Label, UiAutomationId Editor, UiAutomationId? Validation, bool IsInvalid);
