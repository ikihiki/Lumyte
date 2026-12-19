using Lumyte.Graphics.Drawing2D;

namespace Lumyte.UI;

/// <summary>An immutable, detached copy of one element's semantics and logical geometry.</summary>
public sealed class UiAutomationNode
{
    internal UiAutomationNode(UiAutomationId id, UiAutomationId? parentId, string? testId, string? name, UiRole role, Rect2D bounds, Rect2D clippedBounds, bool visible, bool enabled, bool hitTestVisible, bool focusable, bool focused, bool pressed, bool activePress, UiAutomationActions actions, bool transitioning = false, Rect2D contentBounds = default, Rect2D actionableBounds = default, double? value = null, bool isIndeterminate = false, bool? isChecked = null, bool? isSelected = null, UiAutomationId? selectionGroup = null, string? optionKey = null, string? selectedKey = null, UiNumericState? numeric = null, bool? isExpanded = null, UiTreeItemState? treeItem = null, UiGridCellState? gridCell = null, UiFormFieldState? formField = null)
    {
        Id = id;
        ParentId = parentId;
        TestId = testId;
        Name = name;
        Role = role;
        Bounds = bounds;
        ContentBounds = contentBounds;
        ActionableBounds = actionableBounds;
        ClippedBounds = clippedBounds;
        IsVisible = visible;
        IsEnabled = enabled;
        HitTestVisible = hitTestVisible;
        IsFocusable = focusable;
        IsFocused = focused;
        IsPressed = pressed;
        HasActivePress = activePress;
        Actions = actions;
        IsTransitioning = transitioning;
        Value = value;
        IsIndeterminate = isIndeterminate;
        IsChecked = isChecked;
        IsSelected = isSelected;
        SelectionGroup = selectionGroup;
        OptionKey = optionKey;
        SelectedKey = selectedKey;
        Numeric = numeric;
        IsExpanded = isExpanded;
        TreeItem = treeItem;
        GridCell = gridCell;
        FormField = formField;
    }

    /// <summary>Gets the connection identity.</summary>
    public UiAutomationId Id { get; }

    /// <summary>Gets the semantic parent identity.</summary>
    public UiAutomationId? ParentId { get; }

    /// <summary>Gets the explicit test identity.</summary>
    public string? TestId { get; }

    /// <summary>Gets the explicit accessible name.</summary>
    public string? Name { get; }

    /// <summary>Gets the semantic role.</summary>
    public UiRole Role { get; }

    /// <summary>Gets unclipped bounds in surface logical coordinates.</summary>
    public Rect2D Bounds { get; }

    /// <summary>Gets the body bounds in surface logical coordinates.</summary>
    public Rect2D ContentBounds { get; }

    /// <summary>Gets the body intersected with effective input clips.</summary>
    public Rect2D ActionableBounds { get; }

    /// <summary>Gets bounds intersected with ancestor clips and viewport.</summary>
    public Rect2D ClippedBounds { get; }

    /// <summary>Gets a value indicating whether effective ancestor visibility, without area or occlusion checks.</summary>
    public bool IsVisible { get; }

    /// <summary>Gets a value indicating whether effective ancestor enablement.</summary>
    public bool IsEnabled { get; }

    /// <summary>Gets a value indicating whether effective pointer participation.</summary>
    public bool HitTestVisible { get; }

    /// <summary>Gets a value indicating whether eligibility for ordinary focus traversal.</summary>
    public bool IsFocusable { get; }

    /// <summary>Gets a value indicating whether current surface focus.</summary>
    public bool IsFocused { get; }

    /// <summary>Gets a value indicating whether the component pressed state.</summary>
    public bool IsPressed { get; }

    /// <summary>Gets a value indicating whether an active component pointer or key press, even outside its bounds.</summary>
    public bool HasActivePress { get; }

    /// <summary>Gets a value indicating whether an ancestor, element or page transition gates actions.</summary>
    public bool IsTransitioning { get; }

    /// <summary>Gets the optional detached semantic value, finite and between zero and one inclusive.</summary>
    public double? Value { get; }

    /// <summary>Gets a value indicating whether the component represents indeterminate progress.</summary>
    public bool IsIndeterminate { get; }

    /// <summary>Gets detached component selection metadata.</summary>
    public bool? IsChecked { get; }

    /// <summary>Gets detached component selection metadata.</summary>
    public bool? IsSelected { get; }

    /// <summary>Gets detached component selection metadata.</summary>
    public UiAutomationId? SelectionGroup { get; }

    /// <summary>Gets detached component selection metadata.</summary>
    public string? OptionKey { get; }

    /// <summary>Gets detached component selection metadata.</summary>
    public string? SelectedKey { get; }

    /// <summary>Gets component capabilities independent of role.</summary>
    public UiAutomationActions Actions { get; }

    /// <summary>Gets exact numeric metadata, independent of normalized Value.</summary>
    public UiNumericState? Numeric { get; }

    /// <summary>Gets accepted expansion state, or null for other components.</summary>
    public bool? IsExpanded { get; }

    /// <summary>Gets detached logical hierarchy metadata.</summary>
    public UiTreeItemState? TreeItem { get; }

    /// <summary>Gets immutable read-only cell coordinates.</summary>
    public UiGridCellState? GridCell { get; }

    /// <summary>Gets explicit field relationships without inferring visual text.</summary>
    public UiFormFieldState? FormField { get; }
}
