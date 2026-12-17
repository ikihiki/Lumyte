namespace Lumyte.UI;

/// <summary>A passive, replaceable UI configuration.</summary>
public abstract partial class Widget
{
    private UiBoxModifier[] _boxModifiers = [];

    internal ReadOnlySpan<UiBoxModifier> BoxModifiers => _boxModifiers;

    internal void AddModifier(UiBoxModifier modifier) => _boxModifiers = [.. _boxModifiers, modifier];
}
