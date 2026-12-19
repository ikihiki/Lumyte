using System.Numerics;
using BreadcrumbWidget = Lumyte.UI.Controls.Compose.Definitions.Breadcrumb;

namespace Lumyte.UI.Controls;

/// <summary>Owns a copied path while routing ancestor requests through buttons.</summary>
/// <param name="widget">The passive path declaration.</param>
public sealed class BreadcrumbElement(BreadcrumbWidget widget) : UiElement<BreadcrumbWidget>(widget)
{
    private NavigationItem[] _items = NavigationItems.Copy(widget.Items);

    /// <summary>Gets the detached ordered path.</summary>
    public IReadOnlyList<NavigationItem> Items => Array.AsReadOnly((NavigationItem[])_items.Clone());

    internal static void Validate(BreadcrumbWidget declaration)
    {
        _ = NavigationItems.Copy(declaration.Items);
        ArgumentNullException.ThrowIfNull(declaration.ItemTemplate);
    }

    /// <inheritdoc/>
    protected override UiElementContent? BuildContent(Widget next, UiElementBuildContext context)
    {
        var declaration = (BreadcrumbWidget)next;
        Validate(declaration);
        NavigationItem[] items = ReferenceEquals(next, Widget) ? _items : NavigationItems.Copy(declaration.Items);
        Widget[] buttons = items.Select((item, index) => (Widget)Compose.Button(key: item.Key, height: 28, variant: ButtonVariant.Text, automationName: item.Label, isEnabled: index < items.Length - 1, onClick: () => Navigate(declaration, item.Key))[declaration.ItemTemplate!(item)]).ToArray();
        return new UiElementContent(CoreCompose.Flex(orientation: UiOrientation.Horizontal, spacing: 4)[buttons]);
    }

    /// <inheritdoc/>
    protected override Action? PrepareUpdate(BreadcrumbWidget next, UiElementUpdateContext context)
    {
        Validate(next);
        if (ReferenceEquals(next, Widget))
        {
            return null;
        }

        NavigationItem[] items = NavigationItems.Copy(next.Items);
        context.CancelInput();
        return () => _items = items;
    }

    /// <inheritdoc/>
    protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
    {
        Vector2 size = LayoutChild(Children[0], new(0, constraints.MaxWidth, 0, Math.Min(28, constraints.MaxHeight)));
        SetChildOffset(Children[0], Vector2.Zero);
        return constraints.Constrain(size);
    }

    private void Navigate(BreadcrumbWidget declaration, string key)
    {
        if (IsMounted && ReferenceEquals(Widget, declaration) && _items.Take(Math.Max(0, _items.Length - 1)).Any(item => item.Key == key))
        {
            declaration.OnNavigate?.Invoke(key);
        }
    }
}
