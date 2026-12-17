namespace Lumyte.UI;

/// <summary>Exposes a prepared child topology before any live fields are changed.</summary>
public sealed class UiElementUpdateContext
{
    private readonly Widget _next;
    private readonly IReadOnlyList<UiElement>[] _slots;

    internal UiElementUpdateContext(UiSurface surface, Widget next, IReadOnlyList<UiElement>[] slots, UiUseEnvironment? environment)
    {
        Surface = surface;
        _next = next;
        _slots = slots;
        Environment = environment;
    }

    /// <summary>Gets the intended owning surface before publication, including first mount.</summary>
    public UiSurface Surface { get; }

    internal bool InputCancellationRequested { get; private set; }

    private UiUseEnvironment? Environment { get; }

    /// <summary>Requests cancellation of this instance's input ownership after publication.</summary>
    public void CancelInput() => InputCancellationRequested = true;

    /// <summary>Gets the child instances planned for one slot of the next configuration.</summary>
    /// <param name="slot">A declaration slot owned by the next configuration.</param>
    /// <returns>The proposed children, including passive new instances.</returns>
    public IReadOnlyList<UiElement> GetChildren(WidgetChildren slot)
    {
        ArgumentNullException.ThrowIfNull(slot);
        if (!ReferenceEquals(slot.Owner, _next))
        {
            throw new ArgumentException("The slot must belong to the proposed configuration.", nameof(slot));
        }

        return _slots[slot.SlotIndex];
    }

    /// <summary>Reads a proposed scoped value, or an explicit fallback.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="key">The scoped identity.</param>
    /// <param name="fallback">The unprovided value.</param>
    /// <returns>The nearest proposed value or fallback.</returns>
    public T ReadContext<T>(UiContextKey<T> key, T fallback) => UiUseEnvironment.ReadOrDefault(Environment, key, fallback);

    /// <summary>Folds inherited values from outer to inner scopes.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="key">The scoped identity.</param>
    /// <param name="initial">The base value.</param>
    /// <param name="overlay">Combines an inherited and local value.</param>
    /// <returns>The effective value.</returns>
    public T ReadContext<T>(UiContextKey<T> key, T initial, Func<T, T, T> overlay) =>
        UiUseEnvironment.Fold(Environment, key, initial, overlay);
}
