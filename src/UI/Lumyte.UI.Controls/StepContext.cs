namespace Lumyte.UI.Controls;

/// <summary>Immutable presentation data for one step.</summary>
/// <param name="Item">The keyed label.</param>
/// <param name="Index">The zero-based index.</param>
/// <param name="IsCurrent">Whether this is the accepted current step.</param>
/// <param name="IsCompleted">Whether it precedes the current step.</param>
public readonly record struct StepContext(NavigationItem Item, int Index, bool IsCurrent, bool IsCompleted);
