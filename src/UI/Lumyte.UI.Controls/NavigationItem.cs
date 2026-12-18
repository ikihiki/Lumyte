namespace Lumyte.UI.Controls;

/// <summary>An immutable keyed label for navigation controls.</summary>
/// <param name="Key">The nonempty ordinal identity.</param>
/// <param name="Label">The nonempty accessible label.</param>
public sealed record NavigationItem(string Key, string Label);
