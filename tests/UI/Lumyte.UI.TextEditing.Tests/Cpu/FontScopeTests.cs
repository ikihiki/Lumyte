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

    private sealed class FontService : IUiTextLayoutProvider
    {
        public UiTextLayout CreateLayout(Lumyte.TextEditing.TextDocumentSnapshot document, float maximumWidth, Lumyte.UI.Styling.TextStyle? style = null) =>
            throw new NotSupportedException("This test observes adoption without layout.");
    }
}
