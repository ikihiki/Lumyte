namespace Lumyte.UI.Controls;

internal static class NavigationItems
{
    internal static NavigationItem[] Copy(IReadOnlyList<NavigationItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        NavigationItem[] copy = items.ToArray();
        if (copy.Length > 128 || copy.Any(item => item is null || string.IsNullOrWhiteSpace(item.Key) || string.IsNullOrWhiteSpace(item.Label))
            || copy.Select(item => item.Key).Distinct(StringComparer.Ordinal).Count() != copy.Length)
        {
            throw new ArgumentException("At most 128 nonempty ordinal-unique navigation identities are required.", nameof(items));
        }

        return copy;
    }
}
