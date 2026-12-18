using Lumyte.Signals;
using WidgetDefinition = Lumyte.UI.Widget;

namespace Lumyte.UI;

/// <summary>A persistent UI instance with independent configuration, topology and lifetime.</summary>
public partial class UiElement
{
    internal UiUseEnvironment? Contexts { get; set; }

    internal SignalReadSet? ContentReads { get; set; }

    internal virtual bool PrepareViewportContent() => false;

    internal virtual IReadOnlyList<WidgetDefinition>[]? PrepareDeclaredSlots(WidgetDefinition next, IReadOnlyList<WidgetDefinition>[] slots, bool retainUninitialized) => null;

    internal virtual bool RetainUninitializedSlot(int slot) => true;

    internal virtual Action? TakeViewportNotification() => null;

    internal virtual void DiscardViewportPreparation()
    {
    }

    internal virtual void AcceptViewportPreparation()
    {
    }

    internal UiElementContent? PrepareContent(WidgetDefinition next, UiElementBuildContext context) => BuildContent(next, context);

    /// <summary>Queues owned content reconstruction at the next idle tree update; repeated requests coalesce.</summary>
    protected void InvalidateContent() => Surface?.QueueContentRefresh(this);

    /// <summary>Optionally builds an instance-owned content slot before proposed-tree matching and validation.</summary>
    /// <param name="next">The proposed configuration with resolved construction arguments.</param>
    /// <param name="context">The proposed construction environment.</param>
    /// <returns>Prepared content and a publication action, or null to use declaration child slots.</returns>
    protected virtual UiElementContent? BuildContent(WidgetDefinition next, UiElementBuildContext context) => null;

    /// <summary>Reads a borrowed value from this instance's adopted context environment.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="key">The context identity.</param>
    /// <returns>The nearest provided value.</returns>
    protected T ReadContext<T>(UiContextKey<T> key) => UiUseEnvironment.Read(UsesPreparedTopology ? _layoutPreparationContexts : Contexts, key);

    /// <summary>Reads the nearest proposed or adopted scoped value, or a fallback.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="key">The scoped identity.</param>
    /// <param name="fallback">The unprovided value.</param>
    /// <returns>The effective scoped value.</returns>
    protected T ReadContext<T>(UiContextKey<T> key, T fallback) =>
        UiUseEnvironment.ReadOrDefault(UsesPreparedTopology ? _layoutPreparationContexts : Contexts, key, fallback);

    /// <summary>Folds inherited values from outer to inner scopes.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="key">The scoped identity.</param>
    /// <param name="initial">The base value.</param>
    /// <param name="overlay">Combines an inherited and local value.</param>
    /// <returns>The effective value.</returns>
    protected T ReadContext<T>(UiContextKey<T> key, T initial, Func<T, T, T> overlay) =>
        UiUseEnvironment.Fold(UsesPreparedTopology ? _layoutPreparationContexts : Contexts, key, initial, overlay);
}
