using Lumyte.Graphics.Drawing2D;
using Lumyte.Input.Abstractions;
using Lumyte.TextEditing;
using Lumyte.UI.Collections;
using Xunit;

namespace Lumyte.UI.TextEditing.Tests;

/// <summary>Uses the real connection for composite query and tag inputs.</summary>
public sealed partial class ConnectionTests
{
    /// <summary>Search Enter and clear operate on the accepted editor document without duplicate notifications.</summary>
    [Fact]
    public void SearchSubmitsAndClearsThroughTheConnection()
    {
        var changed = new List<string>();
        var submitted = new List<string>();
        using var fixture = new Fixture(content: Collections.Compose.SearchBox(searchContent: () => Lumyte.UI.CoreCompose.SizedBox(width: 20, height: 20), clearContent: () => Lumyte.UI.CoreCompose.SizedBox(width: 20, height: 20), onQueryChanged: changed.Add, onSearch: submitted.Add));
        fixture.Surface.TryFocus(fixture.Editor);
        fixture.Pump();
        TextEditingCommands.ReplaceAll(fixture.Document, "query", TextEditOrigin.Platform);
        fixture.Pump();
        fixture.Surface.Dispatch(new UiKeyInput(Key.Enter, true));
        fixture.Surface.Dispatch(new UiKeyInput(Key.Enter, true, true));
        fixture.Surface.Dispatch(new UiKeyInput(Key.Enter, false));
        fixture.Pump();
        Assert.Equal(new[] { "query" }, submitted);
        Assert.Equal("query", ((SearchBoxElement)fixture.Surface.RootElement).Query);
        UiElement clear = Descendants(fixture.Surface.RootElement).Single(element => element.Widget.AutomationName == "Clear search");
        fixture.Surface.TryFocus(clear);
        fixture.Surface.Dispatch(new UiKeyInput(Key.Enter, true));
        fixture.Surface.Dispatch(new UiKeyInput(Key.Enter, false));
        fixture.Pump();
        Assert.Equal(string.Empty, fixture.Document.CaptureSnapshot().Text);
        Assert.Equal(string.Empty, ((SearchBoxElement)fixture.Surface.RootElement).Query);
        Assert.Equal(new[] { "query", string.Empty }, changed);
    }

    /// <summary>Tag admission trims values, preserves rejected drafts, and removes a tag through its button.</summary>
    [Fact]
    public void TagInputAddsRejectsAndRemovesThroughTheConnection()
    {
        var notifications = new List<IReadOnlyList<string>>();
        using var fixture = new Fixture(content: Collections.Compose.TagInput(tags: new[] { "base" }, maxTags: 2, tagTemplate: _ => Lumyte.UI.CoreCompose.SizedBox(width: 40, height: 20), addContent: () => Lumyte.UI.CoreCompose.SizedBox(width: 20, height: 20), onTagsChanged: notifications.Add));
        fixture.Surface.TryFocus(fixture.Editor);
        fixture.Pump();
        void Enter(string text)
        {
            TextEditingCommands.ReplaceAll(fixture.Document, text, TextEditOrigin.Platform);
            fixture.Pump();
            fixture.Surface.Dispatch(new UiKeyInput(Key.Enter, true));
            fixture.Surface.Dispatch(new UiKeyInput(Key.Enter, false));
            fixture.Pump();
        }

        Enter("  new  ");
        Assert.Equal(new[] { "base", "new" }, ((TagInputElement)fixture.Surface.RootElement).Tags);
        Assert.Equal(string.Empty, fixture.Document.CaptureSnapshot().Text);
        Enter("new");
        Assert.Equal("new", fixture.Document.CaptureSnapshot().Text);
        Enter("third");
        Assert.Equal("third", fixture.Document.CaptureSnapshot().Text);
        Assert.Single(notifications);
        UiElement remove = Descendants(fixture.Surface.RootElement).Single(element => element.Widget.AutomationName == "Remove base");
        fixture.Surface.TryFocus(remove);
        fixture.Surface.Dispatch(new UiKeyInput(Key.Enter, true));
        fixture.Surface.Dispatch(new UiKeyInput(Key.Enter, false));
        fixture.Pump();
        Assert.Equal(new[] { "new" }, ((TagInputElement)fixture.Surface.RootElement).Tags);
        Assert.Equal("third", fixture.Document.CaptureSnapshot().Text);
        Assert.Equal(2, notifications.Count);
    }

    /// <summary>Composition Enter is not interpreted as search submission.</summary>
    [Fact]
    public void SearchDoesNotSubmitCompositionEnter()
    {
        int submitted = 0;
        using var fixture = new Fixture(content: Collections.Compose.SearchBox(searchContent: () => Lumyte.UI.CoreCompose.SizedBox(), clearContent: () => Lumyte.UI.CoreCompose.SizedBox(), onSearch: _ => submitted++));
        fixture.Surface.TryFocus(fixture.Editor);
        fixture.Pump();
        using (TextDocumentTransaction edit = fixture.Document.BeginEdit(TextEditOrigin.Platform))
        {
            edit.SetComposition(new(Guid.NewGuid(), new TextSpan(0, 0), []));
            edit.Commit();
        }

        fixture.Pump();
        fixture.Surface.Dispatch(new UiKeyInput(Key.Enter, true));
        fixture.Surface.Dispatch(new UiKeyInput(Key.Enter, false));
        Assert.Equal(0, submitted);
    }

    /// <summary>A replacement adopts even the original query without remounting the document or echoing a user edit.</summary>
    [Fact]
    public void SearchReplacementRestoresOriginalQuerySilently()
    {
        var changes = new List<string>();
        Widget Build() => Collections.Compose.SearchBox(query: "initial", searchContent: () => Lumyte.UI.CoreCompose.SizedBox(), clearContent: () => Lumyte.UI.CoreCompose.SizedBox(), onQueryChanged: changes.Add);
        using var fixture = new Fixture(content: Build());
        fixture.Surface.TryFocus(fixture.Editor);
        fixture.Pump();
        TextEditingCommands.ReplaceAll(fixture.Document, "edited", TextEditOrigin.Platform);
        fixture.Pump();
        fixture.Surface.Rebuild(UiEditorTextContext.Provide(fixture.Provider, Build()));
        fixture.Pump();
        Assert.Same(fixture.Editor, Descendants(fixture.Surface.RootElement).OfType<TextBoxElement>().Single());
        Assert.Equal("initial", fixture.Document.CaptureSnapshot().Text);
        Assert.Equal("initial", ((SearchBoxElement)fixture.Surface.RootElement).Query);
        Assert.Equal(new[] { "edited" }, changes);
    }

    /// <summary>A replacement clears a tag draft even when the original declaration also started empty.</summary>
    [Fact]
    public void TagReplacementClearsDraftAndEmptyBackspaceRemovesLast()
    {
        Widget Build() => Collections.Compose.TagInput(tags: new[] { "base" }, tagTemplate: _ => Lumyte.UI.CoreCompose.SizedBox(), addContent: () => Lumyte.UI.CoreCompose.SizedBox());
        using var fixture = new Fixture(content: Build());
        fixture.Surface.TryFocus(fixture.Editor);
        fixture.Pump();
        TextEditingCommands.ReplaceAll(fixture.Document, "draft", TextEditOrigin.Platform);
        fixture.Pump();
        fixture.Surface.Rebuild(UiEditorTextContext.Provide(fixture.Provider, Build()));
        fixture.Pump();
        Assert.Equal(string.Empty, fixture.Document.CaptureSnapshot().Text);
        fixture.Surface.TryFocus(fixture.Editor);
        fixture.Surface.Dispatch(new UiKeyInput(Key.Backspace, true));
        fixture.Surface.Dispatch(new UiKeyInput(Key.Backspace, false));
        fixture.Pump();
        Assert.Empty(((TagInputElement)fixture.Surface.RootElement).Tags);
    }

    /// <summary>Read-only search remains submittable but its clear action cannot be focused.</summary>
    [Fact]
    public void ReadOnlySearchSubmitsWithoutClearing()
    {
        var queries = new List<string>();
        using var fixture = new Fixture(content: Collections.Compose.SearchBox(query: "fixed", isReadOnly: true, searchContent: () => Lumyte.UI.CoreCompose.SizedBox(), clearContent: () => Lumyte.UI.CoreCompose.SizedBox(), onSearch: queries.Add));
        UiElement clear = Descendants(fixture.Surface.RootElement).Single(element => element.Widget.AutomationName == "Clear search");
        Assert.False(fixture.Surface.TryFocus(clear));
        fixture.Surface.TryFocus(fixture.Editor);
        fixture.Surface.Dispatch(new UiKeyInput(Key.Enter, true));
        fixture.Surface.Dispatch(new UiKeyInput(Key.Enter, false));
        fixture.Pump();
        Assert.Equal(new[] { "fixed" }, queries);
        Assert.Equal("fixed", fixture.Document.CaptureSnapshot().Text);
    }

    /// <summary>Read-only tag input rejects both removal and submission.</summary>
    [Fact]
    public void ReadOnlyTagsCannotBeRemovedByKeysOrButtons()
    {
        int changes = 0;
        using var fixture = new Fixture(content: Collections.Compose.TagInput(tags: new[] { "fixed" }, isReadOnly: true, tagTemplate: _ => Lumyte.UI.CoreCompose.SizedBox(), addContent: () => Lumyte.UI.CoreCompose.SizedBox(), onTagsChanged: _ => changes++));
        UiElement remove = Descendants(fixture.Surface.RootElement).Single(element => element.Widget.AutomationName == "Remove fixed");
        Assert.False(fixture.Surface.TryFocus(remove));
        fixture.Surface.TryFocus(fixture.Editor);
        fixture.Surface.Dispatch(new UiKeyInput(Key.Backspace, true));
        fixture.Surface.Dispatch(new UiKeyInput(Key.Backspace, false));
        fixture.Surface.Dispatch(new UiKeyInput(Key.Enter, true));
        fixture.Surface.Dispatch(new UiKeyInput(Key.Enter, false));
        fixture.Pump();
        Assert.Equal(new[] { "fixed" }, ((TagInputElement)fixture.Surface.RootElement).Tags);
        Assert.Equal(0, changes);
    }

    /// <summary>Preparing the same passive search declaration preserves a user's accepted query.</summary>
    [Fact]
    public void SameSearchDeclarationPreservesQuery()
    {
        Widget declaration = Collections.Compose.SearchBox(query: "initial", searchContent: () => Lumyte.UI.CoreCompose.SizedBox(), clearContent: () => Lumyte.UI.CoreCompose.SizedBox());
        using var fixture = new Fixture(content: declaration);
        fixture.Surface.TryFocus(fixture.Editor);
        fixture.Pump();
        TextEditingCommands.ReplaceAll(fixture.Document, "edited", TextEditOrigin.Platform);
        fixture.Pump();
        fixture.Surface.Rebuild(declaration);
        fixture.Pump();
        Assert.Equal("edited", fixture.Document.CaptureSnapshot().Text);
        Assert.Equal("edited", ((SearchBoxElement)fixture.Surface.RootElement).Query);
    }

    /// <summary>Owner replacement retires pending input before silently re-adopting the same initial source value.</summary>
    /// <param name="tagInput">Whether to exercise tag draft adoption instead of search query adoption.</param>
    /// <param name="composing">Whether the old session owns a composition rather than queued non-idle input.</param>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void CompositeReplacementWaitsForSessionRelease(bool tagInput, bool composing)
    {
        int notifications = 0;
        Widget Build() => tagInput
            ? Collections.Compose.TagInput(tags: new[] { "base" }, tagTemplate: _ => Lumyte.UI.CoreCompose.SizedBox(), addContent: () => Lumyte.UI.CoreCompose.SizedBox(), onTagsChanged: _ => notifications++)
            : Collections.Compose.SearchBox(query: "initial", searchContent: () => Lumyte.UI.CoreCompose.SizedBox(), clearContent: () => Lumyte.UI.CoreCompose.SizedBox(), onQueryChanged: _ => notifications++, onSearch: _ => notifications++);
        using var fixture = new Fixture(content: Build());
        fixture.Surface.TryFocus(fixture.Editor);
        fixture.Pump();
        Session previous = fixture.Service.Current!;
        previous.DelayRelease = true;
        previous.InputBusy = !composing;
        TextEditingCommands.ReplaceAll(fixture.Document, "old pending edit", TextEditOrigin.Platform);
        if (composing)
        {
            using TextDocumentTransaction edit = fixture.Document.BeginEdit(TextEditOrigin.Platform);
            edit.SetComposition(new(Guid.NewGuid(), new(0, 0), []));
            edit.Replace(new(0, 0), "かな", new(2, 2));
            edit.Commit();
        }

        string before = fixture.Document.CaptureSnapshot().Text;
        try
        {
            fixture.Surface.Rebuild(UiEditorTextContext.Provide(fixture.Provider, Build()));
            fixture.Surface.UpdateTree();
            fixture.Pump();
            Assert.False(previous.IsReleased);
            Assert.False(previous.Status.IsActive);
            Assert.Equal(before, fixture.Document.CaptureSnapshot().Text);
            fixture.Surface.TryFocus(fixture.Editor);
            fixture.Surface.Dispatch(new UiKeyInput(Key.Enter, true));
            fixture.Surface.Dispatch(new UiKeyInput(Key.Enter, false));
            fixture.Pump();
            Assert.Equal(0, notifications);
        }
        finally
        {
            previous.DelayRelease = false;
            previous.InputBusy = false;
        }

        fixture.Pump();
        Assert.True(previous.IsReleased);
        Assert.Null(fixture.Document.CaptureSnapshot().Composition);
        Assert.Equal(tagInput ? string.Empty : "initial", fixture.Document.CaptureSnapshot().Text);
        Assert.Equal(0, notifications);
    }

    /// <summary>Echoing a user's accepted query into a fresh declaration retains focus and the active session.</summary>
    [Fact]
    public void SearchControlledEchoRetainsTheInputSession()
    {
        Widget Build(string query) => Collections.Compose.SearchBox(query: query, searchContent: () => Lumyte.UI.CoreCompose.SizedBox(), clearContent: () => Lumyte.UI.CoreCompose.SizedBox());
        using var fixture = new Fixture(content: Build("initial"));
        fixture.Surface.TryFocus(fixture.Editor);
        fixture.Pump();
        Session previous = fixture.Service.Current!;
        TextEditingCommands.ReplaceAll(fixture.Document, "edited", TextEditOrigin.Platform);
        fixture.Pump();
        fixture.Surface.Rebuild(UiEditorTextContext.Provide(fixture.Provider, Build("edited")));
        fixture.Surface.UpdateTree();
        fixture.Pump();
        Assert.Same(fixture.Editor, fixture.Surface.FocusedElement);
        Assert.Same(previous, fixture.Service.Current);
        Assert.True(previous.Status.IsActive);
        Assert.Equal("edited", fixture.Document.CaptureSnapshot().Text);
    }

    /// <summary>Pending source adoption still delivers focus loss to the editor's caret drawing state.</summary>
    /// <param name="tagInput">Whether to exercise the tag draft rather than the query editor.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PendingCompositeAdoptionClearsCaretOnFocusLoss(bool tagInput)
    {
        Widget Build(string query) => tagInput
            ? Collections.Compose.TagInput(tags: new[] { "base" }, tagTemplate: _ => Lumyte.UI.CoreCompose.SizedBox(), addContent: () => Lumyte.UI.CoreCompose.SizedBox())
            : Collections.Compose.SearchBox(query: query, searchContent: () => Lumyte.UI.CoreCompose.SizedBox(), clearContent: () => Lumyte.UI.CoreCompose.SizedBox());
        using var fixture = new Fixture(content: Build("initial"));
        fixture.Surface.TryFocus(fixture.Editor);
        fixture.Pump();
        TextEditingCommands.ReplaceAll(fixture.Document, "draft", TextEditOrigin.Platform);
        fixture.Pump();
        DrawList2D Draw()
        {
            var canvas = new Canvas2D();
            canvas.Begin();
            fixture.Surface.Record(canvas);
            return canvas.End();
        }

        Assert.Contains(Draw().Commands.OfType<FillRectCommand2D>(), fill => fill.Rect.Width == 1 && fill.Rect.Height == 20);
        Session previous = fixture.Service.Current!;
        previous.DelayRelease = true;
        try
        {
            fixture.Surface.Rebuild(UiEditorTextContext.Provide(fixture.Provider, Build("reset")));
            fixture.Surface.UpdateTree();
            fixture.Pump();
            Assert.Null(fixture.Surface.FocusedElement);
            Assert.False(previous.IsReleased);
            Assert.DoesNotContain(Draw().Commands.OfType<FillRectCommand2D>(), fill => fill.Rect.Width == 1 && fill.Rect.Height == 20);
        }
        finally
        {
            previous.DelayRelease = false;
            fixture.Pump();
        }
    }
}
