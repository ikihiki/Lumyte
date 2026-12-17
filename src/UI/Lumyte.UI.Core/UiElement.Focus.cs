namespace Lumyte.UI;

/// <summary>A persistent UI instance with independent configuration, topology and lifetime.</summary>
public partial class UiElement
{
    internal bool PermitsFocus => CanReceiveFocus;

    internal bool InputFocusable { get; private set; }

    /// <summary>Gets a value indicating whether this component permits focus for its current declaration.</summary>
    protected virtual bool CanReceiveFocus => Widget.Focusable;

    /// <summary>Gets a value indicating whether an otherwise focusable instance participates in ordinary Tab traversal.</summary>
    protected virtual bool IsTabStop => true;

    /// <summary>Gets a value indicating whether this instance and every ancestor are enabled.</summary>
    protected bool IsEffectivelyEnabled
    {
        get
        {
            for (UiElement? current = this; current is not null; current = current.Parent)
            {
                if (!current.Widget.IsEnabled)
                {
                    return false;
                }
            }

            return true;
        }
    }

    internal void NotifyEnabledEnvironmentChanged()
    {
        InvalidateDrawing();
        OnEnabledEnvironmentChanged();
    }

    internal void CollectFocusCandidates(List<UiElement> candidates, object version)
    {
        if (!ReferenceEquals(InputVersion, version))
        {
            return;
        }

        if (InputFocusable && IsTabStop)
        {
            candidates.Add(this);
        }

        for (int index = 0; index < _inputChildren.Count; index++)
        {
            _inputChildren[index].CollectFocusCandidates(candidates, version);
        }
    }

    /// <summary>Observes an enabled-state change on this instance or an ancestor after publication.</summary>
    protected virtual void OnEnabledEnvironmentChanged()
    {
    }
}
