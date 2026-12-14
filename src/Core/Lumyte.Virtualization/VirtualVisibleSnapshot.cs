namespace Lumyte.Virtualization;

/// <summary>Pins immutable visible content. Dispose when its consumer has finished.</summary>
/// <typeparam name="TKey">The stable key type.</typeparam>
/// <typeparam name="TValue">The immutable content type.</typeparam>
public sealed class VirtualVisibleSnapshot<TKey, TValue> : IDisposable
    where TKey : notnull
{
    private Action? _release;

    internal VirtualVisibleSnapshot(IReadOnlyList<VirtualVisibleItem<TKey, TValue>> items, IReadOnlyList<VirtualBounds> unresolved, Action release)
    {
        Items = items;
        UnresolvedBounds = unresolved;
        _release = release;
    }

    /// <summary>Gets the visible items in painter order, valid until disposal.</summary>
    public IReadOnlyList<VirtualVisibleItem<TKey, TValue>> Items { get; }

    /// <summary>Gets regions whose search has not completed within the bounds.</summary>
    public IReadOnlyList<VirtualBounds> UnresolvedBounds { get; }

    /// <summary>Gets a value indicating whether all visible CPU content is ready.</summary>
    public bool IsComplete => UnresolvedBounds.Count == 0 && Items.All(item => item.State == VirtualItemState.Ready);

    /// <summary>Releases the content pins once.</summary>
    public void Dispose() => Interlocked.Exchange(ref _release, null)?.Invoke();
}
