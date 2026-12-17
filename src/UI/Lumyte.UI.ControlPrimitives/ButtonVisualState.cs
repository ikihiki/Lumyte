namespace Lumyte.UI.ControlPrimitives;

/// <summary>Read-only appearance state owned by one button instance.</summary>
/// <param name="IsEnabled">Whether the declaration is enabled.</param>
/// <param name="IsPressed">Whether activation is held.</param>
/// <param name="IsHovered">Whether a hovering pointer hits this subtree.</param>
/// <param name="IsFocused">Whether the instance owns surface focus.</param>
public readonly record struct ButtonVisualState(bool IsEnabled, bool IsPressed, bool IsHovered, bool IsFocused);
