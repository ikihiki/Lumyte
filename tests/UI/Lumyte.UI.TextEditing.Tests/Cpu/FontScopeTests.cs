using Xunit;

namespace Lumyte.UI.TextEditing.Tests;

/// <summary>Checks the public editor construction contract.</summary>
public sealed class FontScopeTests
{
    /// <summary>Editor declarations inherit services rather than accepting per-node providers.</summary>
    [Fact]
    public void EditorDeclarationsDoNotExposeLayoutProvider()
    {
        Assert.Null(typeof(Compose.Definitions.TextBox).GetProperty("LayoutProvider"));
        Assert.Null(typeof(Compose.Definitions.NumericBox).GetProperty("LayoutProvider"));
        Assert.Null(typeof(Compose.Definitions.ImeCandidateView).GetProperty("LayoutProvider"));
    }

    /// <summary>Editing services inherit and swap without replacing the document or element.</summary>
    [Fact]
    public void EditorFontInheritsAndCanBeOverridden()
    {
        var first = new FontService();
        var second = new FontService();
        Widget Build(IUiTextLayoutProvider font) => UiEditorTextContext.Provide(font, CoreCompose.Stack()[Compose.TextBox(text: "first"), UiEditorTextContext.Provide(first, Compose.NumericBox(value: 12))]);
        using var surface = new UiSurface(Build(second));
        TextBoxElement editor = Assert.IsType<TextBoxElement>(surface.RootElement.Children[0]);
        NumericBoxElement numeric = Assert.IsType<NumericBoxElement>(surface.RootElement.Children[1]);
        Assert.Same(second, editor.Font);
        Assert.Same(first, numeric.Font);
        Lumyte.TextEditing.TextDocument document = editor.Document;
        surface.Rebuild(Build(first));
        surface.UpdateTree();
        Assert.Same(editor, surface.RootElement.Children[0]);
        Assert.Same(document, editor.Document);
        Assert.Same(first, editor.Font);
    }

    /// <summary>Changing only typography retains editor focus, document identity and composition.</summary>
    /// <param name="numeric">Whether the editor is a NumericBox.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TypographyChangesPreserveFocus(bool numeric)
    {
        Widget declaration = numeric ? Compose.NumericBox(value: 12) : Compose.TextBox(text: string.Empty);
        Widget Build(float size) => Lumyte.UI.Styling.Compose.Style(new() { Text = new() { FontSize = size } })[
            CoreCompose.Panel()[declaration]];
        using var surface = new UiSurface(Build(16));
        surface.SetViewport(new(100));
        surface.UpdateLayout();
        TextBoxElement editor = Assert.IsAssignableFrom<TextBoxElement>(surface.RootElement.Children[0]);
        Lumyte.TextEditing.TextDocument document = editor.Document;
        Assert.True(surface.TryFocus(editor));
        using (Lumyte.TextEditing.TextDocumentTransaction transaction = document.BeginEdit(Lumyte.TextEditing.TextEditOrigin.Platform))
        {
            transaction.SetComposition(new(Guid.NewGuid(), new(0, 0), []));
            transaction.Commit();
        }

        Lumyte.TextEditing.TextCompositionSnapshot? composition = document.CaptureSnapshot().Composition;
        Assert.NotNull(composition);
        surface.Rebuild(Build(24));
        surface.UpdateLayout();
        Assert.Same(editor, surface.RootElement.Children[0]);
        Assert.Same(editor, surface.FocusedElement);
        Assert.Same(document, editor.Document);
        Assert.Equal(composition, document.CaptureSnapshot().Composition);
    }

    private sealed class FontService : IUiTextLayoutProvider
    {
        public UiTextLayout CreateLayout(Lumyte.TextEditing.TextDocumentSnapshot document, float maximumWidth, Lumyte.UI.Styling.TextStyle? style = null) =>
            throw new NotSupportedException("This test observes adoption without layout.");
    }
}
