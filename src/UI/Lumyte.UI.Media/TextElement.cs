using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using TextWidget = Lumyte.UI.Media.Compose.Definitions.Text;

namespace Lumyte.UI.Media;

/// <summary>Retains the last successfully completed text snapshot for layout and drawing.</summary>
public class TextElement : UiElement<TextWidget>
{
    private Lumyte.UI.Styling.TextStyle? _textStyle;
    private TextLayout2D? _layout;
    private ITextLayoutProvider? _provider;
    private Lumyte.UI.Styling.TextStyle? _layoutStyle;
    private ITextLayoutProvider? _font;
    private string? _value;
    private float _maximumWidth = float.NaN;

    /// <summary>Initializes a new instance of the <see cref="TextElement"/> class.</summary>
    /// <param name="widget">The initial declaration.</param>
    protected internal TextElement(TextWidget widget)
        : base(widget)
    {
    }

    /// <summary>Gets the effective theme typography and inherited local overrides.</summary>
    public Lumyte.UI.Styling.TextStyle TextStyle
    {
        get
        {
            Lumyte.UI.Styling.UiTheme theme = ReadContext(Lumyte.UI.Styling.UiThemeContext.Theme, Lumyte.UI.Styling.StandardThemes.Light);
            return (Lumyte.UI.Styling.ThemeTypography.Default.Body with { Foreground = theme.Colors.OnSurface }).Overlay(theme.Typography.Body).Overlay(ReadContext(Lumyte.UI.Styling.UiStyleContext.Style, Lumyte.UI.Styling.UiStyle.Empty, static (parent, local) => parent.Overlay(local)).Text);
        }
    }

    /// <summary>Gets the last successfully completed snapshot without invoking the provider.</summary>
    public TextLayout2D? CurrentLayout => _layout;

    /// <inheritdoc/>
    protected override bool CacheRetainedDrawing => true;

    /// <inheritdoc/>
    protected override bool SupportsTransitionCapture => GetType() == typeof(TextElement) && Widget.GetType() == typeof(TextWidget);

    /// <inheritdoc/>
    protected override UiAutomationActions AutomationActions => UiAutomationActions.None;

    /// <inheritdoc/>
    protected override bool CanReceiveFocus => false;

    /// <inheritdoc/>
    // A declaration-only hook cannot compare both completed width-dependent layouts.
    protected override bool CanReuseTransitionCapture(Widget other) => false;

    /// <inheritdoc/>
    protected override UiInvalidation CompareConfiguration(TextWidget previous, TextWidget next) =>
        previous.Value == next.Value
            ? UiInvalidation.None : UiInvalidation.Layout | UiInvalidation.Visual;

    /// <inheritdoc/>
    protected override Action? PrepareUpdate(TextWidget next, UiElementUpdateContext context)
    {
        ITextLayoutProvider font = context.ReadContext(UiTextContext.Font, null)
            ?? throw new InvalidOperationException("Text requires a host text service. Register ITextLayoutProvider with the UI host.");
        Lumyte.UI.Styling.UiTheme theme = context.ReadContext(Lumyte.UI.Styling.UiThemeContext.Theme, Lumyte.UI.Styling.StandardThemes.Light);
        Lumyte.UI.Styling.TextStyle style = (Lumyte.UI.Styling.ThemeTypography.Default.Body with { Foreground = theme.Colors.OnSurface }).Overlay(theme.Typography.Body).Overlay(context.ReadContext(Lumyte.UI.Styling.UiStyleContext.Style, Lumyte.UI.Styling.UiStyle.Empty, static (parent, local) => parent.Overlay(local)).Text);
        return ReferenceEquals(_font, font) && _textStyle == style ? null : () =>
        {
            _font = font;
            _textStyle = style;
            InvalidateLayout();
            InvalidateDrawing();
        };
    }

    /// <inheritdoc/>
    protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
    {
        ITextLayoutProvider provider = ReadContext(UiTextContext.Font, null)
            ?? throw new InvalidOperationException("Text requires an inherited font service.");
        if (_layout is null || _maximumWidth != constraints.MaxWidth || _value != Widget.Value
            || (!ReferenceEquals(_provider, provider) || _layoutStyle != TextStyle))
        {
            TextLayout2D layout = provider.CreateLayout(Widget.Value, constraints.MaxWidth, TextStyle)
                ?? throw new InvalidOperationException("The text provider returned no snapshot.");
            _layout = layout;
            _provider = provider;
            _layoutStyle = TextStyle;
            _value = Widget.Value;
            _maximumWidth = constraints.MaxWidth;
            InvalidateDrawing();
        }

        return constraints.Constrain(new(_layout.AdvanceBounds.Width, _layout.AdvanceBounds.Height));
    }

    /// <inheritdoc/>
    protected override void OnRecord(DrawingCanvas2D canvas)
    {
        if (_layout is not null && ContentSize.X > 0 && ContentSize.Y > 0)
        {
            canvas.DrawText(_layout);
        }
    }
}
