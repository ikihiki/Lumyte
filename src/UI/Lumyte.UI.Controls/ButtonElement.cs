using System.Numerics;
using Lumyte.UI.ControlPrimitives;
using Lumyte.UI.Controls;
using Lumyte.UI.Styling;
using ButtonWidget = Lumyte.UI.Controls.Compose.Definitions.Button;

namespace Lumyte.UI;

/// <summary>Implements persistent button layout independently of replaceable declarations.</summary>
public partial class ButtonElement : ButtonElementBase<ButtonWidget>
{
    private UiTheme _theme = StandardThemes.Light;
    private ButtonStyle _style = ButtonStyle.Default;

    /// <summary>Initializes a new instance of the <see cref="ButtonElement"/> class.</summary>
    /// <param name="widget">The initial configuration.</param>
    protected internal ButtonElement(ButtonWidget widget)
        : base(widget)
    {
    }

    /// <inheritdoc/>
    protected override Action? Click => Widget.OnClick;

    /// <inheritdoc/>
    protected override WidgetChildren ContentSlot => Widget.Children;

    /// <inheritdoc/>
    protected override bool CacheRetainedDrawing => true;

    /// <inheritdoc/>
    protected override bool SupportsTransitionCapture => Widget.GetType() == typeof(ButtonWidget);

    /// <inheritdoc/>
    protected override bool CanReuseTransitionCapture(Lumyte.UI.Widget other) => false;

    /// <inheritdoc/>
    protected override UiInvalidation CompareConfiguration(ButtonWidget previous, ButtonWidget next)
    {
        UiInvalidation result = previous.Size == next.Size ? UiInvalidation.None : UiInvalidation.Layout;
        if (previous.Style != next.Style || previous.Variant != next.Variant)
        {
            result |= UiInvalidation.Visual;
        }

        if (previous.BackgroundChildren.IsInitialized != next.BackgroundChildren.IsInitialized)
        {
            result |= UiInvalidation.Layout | UiInvalidation.Visual;
        }

        return result;
    }

    /// <inheritdoc/>
    protected override Action? PrepareUpdate(ButtonWidget next, UiElementUpdateContext context)
    {
        UiTheme theme = context.ReadContext(UiThemeContext.Theme, StandardThemes.Light);
        UiStyle scoped = context.ReadContext(UiStyleContext.Style, UiStyle.Empty, static (parent, local) => parent.Overlay(local));
        var resolver = new ThemeResolver(theme, scoped);
        theme = resolver.ResolveTheme();
        ButtonStyle style = theme.Get(ButtonStyle.ThemeKey, ButtonStyle.Default).Overlay(scoped.Get(ButtonStyle.ThemeKey, ButtonStyle.Default)).Overlay(next.Style).ResolveTokens(resolver);
        style.Validate();
        if (_theme.Colors == theme.Colors && _style == style)
        {
            return null;
        }

        return () =>
        {
            _theme = theme;
            _style = style;
        };
    }

    /// <inheritdoc/>
    protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
    {
        float padding = Widget.BackgroundChildren.IsInitialized ? 0 : Widget.Size switch
        {
            ControlSize.Small => 6,
            ControlSize.Large => 14,
            ControlSize.Medium => 10,
            _ => 0,
        };
        var contentConstraints = new UiBoxConstraints(0, Math.Max(0, constraints.MaxWidth - (2 * padding)), 0, Math.Max(0, constraints.MaxHeight - (2 * padding)));
        Vector2 contentSize = Vector2.Zero;
        foreach (UiElement child in GetChildren(Widget.Children))
        {
            contentSize = LayoutChild(child, contentConstraints);
            SetChildOffset(child, new(padding));
        }

        Vector2 size = constraints.Constrain(contentSize + new Vector2(2 * padding));
        foreach (UiElement child in GetChildren(Widget.BackgroundChildren))
        {
            LayoutChild(child, UiBoxConstraints.Tight(size));
            SetChildOffset(child, Vector2.Zero);
        }

        return size;
    }
}
