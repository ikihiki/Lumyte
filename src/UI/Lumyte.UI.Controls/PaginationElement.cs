using System.Globalization;
using System.Numerics;
using PaginationWidget = Lumyte.UI.Controls.Compose.Definitions.Pagination;

namespace Lumyte.UI.Controls;

/// <summary>Owns an accepted page and realizes only a bounded button window.</summary>
/// <param name="widget">The passive pagination declaration.</param>
public sealed class PaginationElement(PaginationWidget widget) : UiElement<PaginationWidget>(widget)
{
    /// <summary>Gets the accepted zero-based page, or -1 for empty results.</summary>
    public int PageIndex { get; private set; } = Adopt(widget);

    internal static void Validate(PaginationWidget declaration)
    {
        ArgumentNullException.ThrowIfNull(declaration.PageTemplate);
        ArgumentNullException.ThrowIfNull(declaration.PreviousContent);
        ArgumentNullException.ThrowIfNull(declaration.NextContent);
        if (declaration.PageCount < 0 || declaration.PageIndex < 0 || declaration.VisiblePages is < 1 or > 31)
        {
            throw new ArgumentOutOfRangeException(nameof(declaration));
        }
    }

    /// <inheritdoc/>
    protected override UiElementContent? BuildContent(Widget next, UiElementBuildContext context)
    {
        var declaration = (PaginationWidget)next;
        Validate(declaration);
        int current = ReferenceEquals(next, Widget) ? PageIndex : Adopt(declaration);
        var buttons = new List<Widget>
        {
            Compose.Button(key: "previous", height: 28, automationName: "Previous page", isEnabled: current > 0, onClick: () => Navigate(declaration, PageIndex - 1))[declaration.PreviousContent!()],
        };
        int length = Math.Min(declaration.VisiblePages, declaration.PageCount);
        int start = Math.Clamp(current - (length / 2), 0, Math.Max(0, declaration.PageCount - length));
        foreach (int page in Enumerable.Range(start, length))
        {
            int index = page;
            buttons.Add(Compose.Button(key: "page:" + page.ToString(CultureInfo.InvariantCulture), height: 28, automationName: "Page " + (page + 1).ToString(CultureInfo.InvariantCulture), isEnabled: page != current, variant: page == current ? ButtonVariant.Filled : ButtonVariant.Text, onClick: () => Navigate(declaration, index))[declaration.PageTemplate!(page)]);
        }

        buttons.Add(Compose.Button(key: "next", height: 28, automationName: "Next page", isEnabled: current >= 0 && current < declaration.PageCount - 1, onClick: () => Navigate(declaration, PageIndex + 1))[declaration.NextContent!()]);
        return new UiElementContent(CoreCompose.Flex(orientation: UiOrientation.Horizontal, spacing: 4)[buttons.ToArray()]);
    }

    /// <inheritdoc/>
    protected override Action? PrepareUpdate(PaginationWidget next, UiElementUpdateContext context)
    {
        Validate(next);
        if (ReferenceEquals(next, Widget))
        {
            return null;
        }

        int page = Adopt(next);
        context.CancelInput();
        return () => PageIndex = page;
    }

    /// <inheritdoc/>
    protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
    {
        Vector2 size = LayoutChild(Children[0], new(0, constraints.MaxWidth, 0, Math.Min(28, constraints.MaxHeight)));
        SetChildOffset(Children[0], Vector2.Zero);
        return constraints.Constrain(size);
    }

    private static int Adopt(PaginationWidget declaration)
    {
        Validate(declaration);
        return declaration.PageCount == 0 ? -1 : Math.Clamp(declaration.PageIndex, 0, declaration.PageCount - 1);
    }

    private void Navigate(PaginationWidget declaration, int page)
    {
        if (!IsMounted || !ReferenceEquals(Widget, declaration) || page < 0 || page >= declaration.PageCount || page == PageIndex)
        {
            return;
        }

        PageIndex = page;
        InvalidateContent();
        declaration.OnPageChanged?.Invoke(page);
    }
}
