using System.Numerics;

namespace Lumyte.UI;

/// <summary>Provides semantic state and side-effect-free routing for mounted instances.</summary>
public partial class UiElement
{
    /// <summary>Gets the nonreused identity of this mounted instance.</summary>
    public UiAutomationId AutomationId { get; private set; }

    internal UiAutomationExposure EffectiveAutomationExposure => AutomationExposure;

    internal IEnumerable<UiElement> AutomationChildren => GetAutomationChildren();

    internal UiAutomationActions SupportedActions => AutomationActions;

    internal double? SemanticAutomationValue => AutomationValue;

    internal Lumyte.Graphics.Drawing2D.Rect2D SemanticActionRegion => AutomationActionRegion;

    internal UiNumericState? SemanticNumericState => NumericState;

    internal bool AutomationIndeterminate => IsAutomationIndeterminate;

    internal bool AutomationPressed => IsAutomationPressed;

    internal bool AutomationActivePress => HasAutomationActivePress;

    internal bool? SemanticAutomationExpanded => AutomationExpanded;

    internal UiTreeItemState? SemanticTreeItem => AutomationTreeItem;

    internal UiFormFieldState? SemanticFormField => AutomationFormField;

    internal UiGridCellState? SemanticGridCell => AutomationGridCell;

    internal bool? SemanticAutomationChecked => AutomationChecked;

    internal bool? SemanticAutomationSelected => AutomationSelected;

    internal UiAutomationId? SemanticAutomationSelectionGroup => AutomationSelectionGroup;

    internal string? SemanticAutomationOptionKey => AutomationOptionKey;

    internal string? SemanticAutomationSelectedKey => AutomationSelectedKey;

    /// <summary>Gets explicit label, editor and validation relationships.</summary>
    protected virtual UiFormFieldState? AutomationFormField => null;

    /// <summary>Gets immutable read-only cell coordinates.</summary>
    protected virtual UiGridCellState? AutomationGridCell => null;

    /// <summary>Gets logical tree parent keys and depth without requiring ancestor realizations.</summary>
    protected virtual UiTreeItemState? AutomationTreeItem => null;

    /// <summary>Gets the body-local region used to choose ordinary automation input points.</summary>
    protected virtual Lumyte.Graphics.Drawing2D.Rect2D AutomationActionRegion => new(0, 0, ContentSize.X, ContentSize.Y);

    /// <summary>Gets detached finite numeric values without disclosing editable text.</summary>
    protected virtual UiNumericState? NumericState => null;

    /// <summary>Gets the detached component selection metadata.</summary>
    protected virtual bool? AutomationChecked => null;

    /// <summary>Gets accepted expansion state for a collapsible component.</summary>
    protected virtual bool? AutomationExpanded => null;

    /// <summary>Gets the detached component selection metadata.</summary>
    protected virtual bool? AutomationSelected => null;

    /// <summary>Gets the detached component selection metadata.</summary>
    protected virtual UiAutomationId? AutomationSelectionGroup => null;

    /// <summary>Gets the detached component selection metadata.</summary>
    protected virtual string? AutomationOptionKey => null;

    /// <summary>Gets the detached component selection metadata.</summary>
    protected virtual string? AutomationSelectedKey => null;

    /// <summary>Gets the metadata and subtree exposure policy.</summary>
    protected virtual UiAutomationExposure AutomationExposure => UiAutomationExposure.Default;

    /// <summary>Gets actual component capabilities, independently of role.</summary>
    protected virtual UiAutomationActions AutomationActions => Widget.Focusable ? UiAutomationActions.Focus : UiAutomationActions.None;

    /// <summary>Gets the optional semantic value; when present it must be finite and between zero and one inclusive.</summary>
    /// <remarks>Must be side-effect free. Invalid values cause snapshot capture to throw InvalidOperationException; redacted subtrees do not read this hook.</remarks>
    protected virtual double? AutomationValue => null;

    /// <summary>Gets a value indicating whether the component represents indeterminate progress.</summary>
    /// <remarks>Must be side-effect free. Redacted subtrees expose false without reading this hook.</remarks>
    protected virtual bool IsAutomationIndeterminate => false;

    /// <summary>Gets a value indicating whether there is component-specific pressed presentation.</summary>
    protected virtual bool IsAutomationPressed => false;

    /// <summary>Gets a value indicating whether there is a component-owned active press, including outside capture.</summary>
    protected virtual bool HasAutomationActivePress => false;

    internal UiInputResult InvokePointerProbe(Vector2 localPosition) => OnProbePointerDown(localPosition);

    /// <summary>Returns distinct direct semantic children in preorder; the default includes all registered collections.</summary>
    /// <returns>The children exposed to UI tools.</returns>
    protected virtual IEnumerable<UiElement> GetAutomationChildren() => Children;

    /// <summary>Predicts this component's pointer Down routing without side effects; input consumers override this alongside OnInput.</summary>
    /// <param name="localPosition">The input position relative to this component.</param>
    /// <returns>The same propagation decision as ordinary pointer Down.</returns>
    protected virtual UiInputResult OnProbePointerDown(Vector2 localPosition) => UiInputResult.Unhandled;
}
