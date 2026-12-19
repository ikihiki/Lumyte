using System.Numerics;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.UI;

/// <summary>Connects a element tree with caller-managed synchronization.</summary>
public sealed partial class UiSurface
{
    private readonly Guid _automationSurfaceId = Guid.NewGuid();
    private ulong _automationIdentity;
    private ulong _automationSequence;

    /// <summary>Completes pending layout and copies the semantic tree; call sequentially with normal UI work.</summary>
    /// <returns>A detached immutable snapshot, without widgets or callbacks.</returns>
    public UiAutomationSnapshot CaptureAutomationSnapshot()
    {
        ThrowIfDisposed();
        UpdateLayout();
        var nodes = new List<UiAutomationNode>();
        Visit(_rootElement, null, Vector2.Zero, UiInputBounds.From(Vector2.Zero, _viewport), true, true, true);
        return new(_automationSurfaceId, checked(++_automationSequence), nodes.ToArray(), _viewport);

        void Visit(UiElement element, UiAutomationId? parent, Vector2 parentOrigin, UiInputBounds ancestorClip, bool visible, bool enabled, bool hitTestVisible)
        {
            Vector2 origin = UiInputGeometry.Origin(element, parentOrigin);
            Vector2 bodyOrigin = UiLayoutMath.Add(origin, element.ContentOffset);
            var bounds = UiInputBounds.From(origin, element.Size);
            UiInputBounds clipped = bounds.Intersect(ancestorClip);
            visible &= element.LayoutVisible;
            enabled &= element.Widget.IsEnabled;
            hitTestVisible &= element.Widget.HitTestVisible;
            bool focusable = ReferenceEquals(element.InputVersion, _inputVersion) && element.InputFocusable;
            bool redacted = element.EffectiveAutomationExposure == UiAutomationExposure.RedactedSubtree;
            double? value = redacted ? null : element.SemanticAutomationValue;
            if (value is double number && (!double.IsFinite(number) || number < 0 || number > 1))
            {
                throw new InvalidOperationException("Semantic automation values must be finite and between zero and one inclusive.");
            }

            UiNumericState? numeric = redacted ? null : element.SemanticNumericState;
            numeric?.Validate();
            bool indeterminate = !redacted && element.AutomationIndeterminate;
            Rect2D actionRegion = redacted ? new(0, 0, element.ContentSize.X, element.ContentSize.Y) : element.SemanticActionRegion;
            if (!float.IsFinite(actionRegion.X) || !float.IsFinite(actionRegion.Y) || !float.IsFinite(actionRegion.Width) || !float.IsFinite(actionRegion.Height)
                || actionRegion.Width < 0 || actionRegion.Height < 0)
            {
                throw new InvalidOperationException("Automation action regions must be finite and nonnegative in size.");
            }

            nodes.Add(new(element.AutomationId, parent, redacted ? null : element.Widget.TestId, redacted ? null : element.Widget.AutomationName, element.Widget.Role, Rectangle(bounds), Rectangle(clipped), visible, enabled, hitTestVisible, focusable, IsFocused(element), element.AutomationPressed, element.AutomationActivePress, element.SupportedActions, element.IsTransitioning, Rectangle(UiInputBounds.From(bodyOrigin, element.ContentSize)), Rectangle(element.InputBounds.Intersect(UiInputBounds.From(bodyOrigin + new Vector2(actionRegion.X, actionRegion.Y), new Vector2(actionRegion.Width, actionRegion.Height)))), value, indeterminate, redacted ? null : element.SemanticAutomationChecked, redacted ? null : element.SemanticAutomationSelected, redacted ? null : element.SemanticAutomationSelectionGroup, redacted ? null : element.SemanticAutomationOptionKey, redacted ? null : element.SemanticAutomationSelectedKey, numeric, redacted ? null : element.SemanticAutomationExpanded, redacted ? null : element.SemanticTreeItem, redacted ? null : element.SemanticGridCell, redacted ? null : element.SemanticFormField));
            if (redacted)
            {
                return;
            }

            var distinct = new HashSet<UiElement>(ReferenceEqualityComparer.Instance);
            IEnumerable<UiElement> children = element.AutomationChildren ?? throw new InvalidOperationException("Semantic children cannot be null.");
            foreach (UiElement child in children)
            {
                if (child is null || !ReferenceEquals(child.Parent, element) || !ReferenceEquals(child.Surface, this) || !distinct.Add(child))
                {
                    throw new InvalidOperationException("Semantic children must be distinct connected direct children.");
                }

                Visit(child, element.AutomationId, bodyOrigin, element.Widget.ClipToBounds ? clipped : ancestorClip, visible, enabled, hitTestVisible);
            }
        }
    }

    /// <summary>Probes prepared pointer geometry and component routing without delivering input.</summary>
    /// <param name="logicalPosition">A finite surface-local position.</param>
    /// <returns>The hit element and accepting Click component, if present.</returns>
    public UiPointerProbe ProbePointer(Vector2 logicalPosition)
    {
        ThrowIfDisposed();
        if (!float.IsFinite(logicalPosition.X) || !float.IsFinite(logicalPosition.Y))
        {
            throw new ArgumentOutOfRangeException(nameof(logicalPosition));
        }

        UpdateLayout();
        UiElement? hit = UiInputGeometry.Contains(Vector2.Zero, _viewport, logicalPosition) ? _rootElement.FindInputHit(logicalPosition, _inputVersion) : null;
        for (UiElement? node = hit; node is not null; node = node.Parent)
        {
            UiInputResult result = node.InvokePointerProbe(logicalPosition - node.InputOrigin);
            if (result != UiInputResult.Unhandled)
            {
                UiAutomationId? target = result == UiInputResult.Handled && (node.SupportedActions & UiAutomationActions.Click) != 0 ? node.AutomationId : null;
                return RedactProbe(hit, target);
            }
        }

        return RedactProbe(hit, null);
    }

    /// <summary>Probes the ordinary wheel hit without pointer activation callbacks.</summary>
    /// <param name="logicalPosition">A surface-local position.</param>
    /// <returns>The deepest visible input hit.</returns>
    public UiAutomationId? ProbeWheel(Vector2 logicalPosition)
    {
        ThrowIfDisposed();
        if (!float.IsFinite(logicalPosition.X) || !float.IsFinite(logicalPosition.Y))
        {
            throw new ArgumentOutOfRangeException(nameof(logicalPosition));
        }

        UpdateLayout();
        return RedactProbe(HitTest(logicalPosition), null).HitElement;
    }

    internal UiAutomationId AllocateAutomationId() => new(_automationSurfaceId, checked(++_automationIdentity));

    private static UiPointerProbe RedactProbe(UiElement? hit, UiAutomationId? target)
    {
        UiElement? boundary = null;
        for (UiElement? node = hit; node is not null; node = node.Parent)
        {
            if (node.EffectiveAutomationExposure == UiAutomationExposure.RedactedSubtree)
            {
                boundary = node;
            }
        }

        return boundary is null ? new(hit?.AutomationId, target) : new(boundary.AutomationId, null);
    }

    private static Rect2D Rectangle(UiInputBounds bounds)
    {
        _ = UiLayoutMath.FiniteFloat(bounds.Right);
        _ = UiLayoutMath.FiniteFloat(bounds.Bottom);
        return new(
            UiLayoutMath.FiniteFloat(bounds.Left),
            UiLayoutMath.FiniteFloat(bounds.Top),
            UiLayoutMath.FiniteFloat(bounds.Width),
            UiLayoutMath.FiniteFloat(bounds.Height));
    }
}
