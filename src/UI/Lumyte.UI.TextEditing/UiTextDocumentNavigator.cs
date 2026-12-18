using Lumyte.TextEditing;

namespace Lumyte.UI.TextEditing;

/// <summary>Provides CPU-only visual navigation without retaining a widget or surface.</summary>
public sealed class UiTextDocumentNavigator : ITextDocumentNavigator
{
    private readonly Func<Lumyte.UI.Styling.TextStyle>? _style;
    private IUiTextLayoutProvider _provider;
    private bool _password;
    private float _maximumWidth = float.PositiveInfinity;

    /// <summary>Initializes a new instance of the <see cref = "UiTextDocumentNavigator"/> class.</summary>
    /// <param name = "provider">The borrowed CPU layout provider.</param>
    /// <param name="style">Reads the current resource-free typography of the editor.</param>
    public UiTextDocumentNavigator(IUiTextLayoutProvider provider, Func<Lumyte.UI.Styling.TextStyle>? style = null)
    {
        ArgumentNullException.ThrowIfNull(provider);
        _provider = provider;
        _style = style;
    }

    /// <inheritdoc/>
    public TextSelection Navigate(TextDocumentSnapshot document, TextNavigation direction, bool extend)
    {
        TextDocumentSnapshot drawing = _password ? document with { Text = new string('●', document.Text.Length), CommittedText = new string('●', document.CommittedText.Length), Composition = null } : document;
        UiTextLayout layout = _provider.CreateLayout(drawing, _maximumWidth, _style?.Invoke());
        var current = new UiTextCaret(document.Selection.Active, document.Selection.ActiveAffinity);
        UiTextCaret next = direction switch
        {
            TextNavigation.Previous => layout.MoveCaret(current, false),
            TextNavigation.Next => layout.MoveCaret(current, true),
            TextNavigation.Start => layout.CaretStops.FirstOrDefault(),
            TextNavigation.End => layout.CaretStops.LastOrDefault(),
            _ => throw new ArgumentOutOfRangeException(nameof(direction)),
        };
        if (_password && next.Position > 0 && next.Position < document.Text.Length && char.IsLowSurrogate(document.Text[next.Position]))
        {
            next = next with { Position = direction == TextNavigation.Next ? next.Position + 1 : next.Position - 1 };
        }

        return new(extend ? document.Selection.Anchor : next.Position, next.Position, extend ? document.Selection.AnchorAffinity : next.Affinity, next.Affinity);
    }

    internal void UpdateProvider(IUiTextLayoutProvider provider, bool password = false, float maximumWidth = float.PositiveInfinity)
    {
        _provider = provider;
        _password = password;
        _maximumWidth = maximumWidth;
    }
}
