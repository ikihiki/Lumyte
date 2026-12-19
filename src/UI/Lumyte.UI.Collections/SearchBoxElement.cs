using System.Numerics;
using Lumyte.TextEditing;
using SearchWidget = Lumyte.UI.Collections.Compose.Definitions.SearchBox;

namespace Lumyte.UI.Collections;

/// <summary>Owns search query state independently for each mounted instance.</summary>
/// <param name="widget">The passive search configuration.</param>
public sealed class SearchBoxElement(SearchWidget widget) : UiElement<SearchWidget>(widget)
{
    /// <summary>Gets the accepted query.</summary>
    public string Query { get; private set; } = TextDocument.Normalize(widget.Query);

    /// <inheritdoc/>
    protected override UiElementContent? BuildContent(Widget next, UiElementBuildContext context)
    {
        var declaration = (SearchWidget)next;
        ArgumentNullException.ThrowIfNull(declaration.SearchContent);
        ArgumentNullException.ThrowIfNull(declaration.ClearContent);
        string query = ReferenceEquals(next, Widget) ? Query : TextDocument.Normalize(declaration.Query);
        var editor = new MediumTextEditor
        {
            Key = "query",
            Owner = declaration,
            Text = query,
            Style = declaration.EditorStyle,
            IsReadOnly = declaration.IsReadOnly,
            AutomationName = declaration.AutomationName ?? "Search query",
            Height = 28,
            OnTextChanged = change => Change(declaration, change.Text),
            Submitted = value => Search(declaration, value),
        };
        return new UiElementContent(CoreCompose.Flex(orientation: UiOrientation.Horizontal, spacing: 4, crossAxisAlignment: UiCrossAxisAlignment.Stretch)[
            CoreCompose.Panel(with: [CoreCompose.Flex.Expanded()])[editor],
            Controls.Compose.Button(key: "clear", width: 32, automationName: "Clear search", isEnabled: !declaration.IsReadOnly, onClick: () => Clear(declaration))[declaration.ClearContent!()],
            Controls.Compose.Button(key: "search", width: 48, automationName: "Search", onClick: () => Search(declaration, MediumTextEditorElement.Find(this)))[declaration.SearchContent!()]]);
    }

    /// <inheritdoc/>
    protected override Action? PrepareUpdate(SearchWidget next, UiElementUpdateContext context)
    {
        if (ReferenceEquals(next, Widget))
        {
            return null;
        }

        string query = TextDocument.Normalize(next.Query);
        return () => Query = query;
    }

    /// <inheritdoc/>
    protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
    {
        Vector2 desired = constraints.Constrain(new(constraints.HasBoundedWidth ? constraints.MaxWidth : 280, 28));
        LayoutChild(Children[0], UiBoxConstraints.Tight(desired));
        SetChildOffset(Children[0], Vector2.Zero);
        return desired;
    }

    private void Clear(SearchWidget declaration)
    {
        if (IsMounted && ReferenceEquals(Widget, declaration) && !declaration.IsReadOnly)
        {
            MediumTextEditorElement.Find(this)?.SetText(string.Empty);
        }
    }

    private void Change(SearchWidget declaration, string value)
    {
        if (IsMounted && ReferenceEquals(Widget, declaration) && Query != value)
        {
            Query = value;
            declaration.OnQueryChanged?.Invoke(value);
        }
    }

    private void Search(SearchWidget declaration, MediumTextEditorElement? editor)
    {
        if (IsMounted && ReferenceEquals(Widget, declaration) && editor?.Document.CaptureSnapshot() is { Composition: null } snapshot)
        {
            Query = snapshot.CommittedText;
            declaration.OnSearch?.Invoke(Query);
        }
    }
}
