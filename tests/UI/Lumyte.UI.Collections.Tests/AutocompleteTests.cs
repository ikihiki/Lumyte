using System.Numerics;
using Lumyte.Input.Abstractions;
using Xunit;
using static Lumyte.UI.Collections.Compose;
using static Lumyte.UI.CoreCompose;

namespace Lumyte.UI.Collections.Tests;

/// <summary>Checks filtered suggestions through real input dispatch.</summary>
public sealed class AutocompleteTests
{
    /// <summary>Candidate normalization uses committed text for the caret and text notification.</summary>
    /// <param name="candidate">The original candidate.</param>
    [Theory]
    [InlineData("a\r\nb")]
    [InlineData("a\nb")]
    [InlineData("a\rb")]
    public void CandidateBreaksNormalizeBeforeSelection(string candidate)
    {
        var events = new List<string>();
        using var surface = new UiSurface(Autocomplete(width: 200, height: 30, candidates: new[] { candidate }, popupHost: new Host(), itemTemplate: _ => SizedBox(height: 20), onTextChanged: x => events.Add(x.Text), onSelected: x => events.Add(x)));
        Focus(surface);
        Press(surface, Key.ArrowDown);
        Press(surface, Key.Enter);
        AutocompleteElement editor = Assert.IsType<AutocompleteElement>(surface.RootElement);
        Assert.Equal("a b", editor.Document.CaptureSnapshot().Text);
        Assert.Equal(3, editor.Document.CaptureSnapshot().Selection.Active);
        Assert.Equal(new[] { "a b", candidate }, events);
    }

    /// <summary>Filtering, limiting, selection and Escape share one popup owner.</summary>
    [Fact]
    public void FiltersSelectsAndCancels()
    {
        var host = new Host();
        string? selected = null;
        using var surface = new UiSurface(Autocomplete(width: 200, height: 30, text: "ap", candidates: new[] { "Apple", "Apricot", "Pear" }, maxSuggestions: 1, popupHost: host, itemTemplate: _ => SizedBox(height: 20), onSelected: x => selected = x));
        surface.SetViewport(new(200, 30));
        surface.UpdateLayout();
        Assert.True(surface.TryFocus(surface.RootElement));
        surface.Dispatch(new UiKeyInput(Key.ArrowDown, true));
        surface.Dispatch(new UiKeyInput(Key.ArrowDown, false));
        AutocompleteElement editor = Assert.IsType<AutocompleteElement>(surface.RootElement);
        Assert.Equal(new[] { "Apple" }, editor.Suggestions);
        Assert.True(editor.IsExpanded);
        surface.Dispatch(new UiKeyInput(Key.Enter, true));
        surface.Dispatch(new UiKeyInput(Key.Enter, false));
        Assert.Equal("Apple", selected);
        Assert.Equal("Apple", editor.Document.CaptureSnapshot().CommittedText);
        Assert.False(editor.IsExpanded);
        surface.Dispatch(new UiKeyInput(Key.ArrowDown, true));
        surface.Dispatch(new UiKeyInput(Key.ArrowDown, false));
        surface.Dispatch(new UiKeyInput(Key.Escape, true));
        Assert.False(editor.IsExpanded);
        Assert.Equal(2, host.Closed);
    }

    /// <summary>Candidate pointer activation runs through the ordinary popup ListBox.</summary>
    [Fact]
    public void PointerSelectsCandidate()
    {
        var host = new PointerHost();
        string? selected = null;
        using var surface = new UiSurface(Autocomplete(width: 200, height: 30, candidates: new[] { "Alpha", "Beta" }, popupHost: host, itemTemplate: _ => SizedBox(height: 20), onSelected: x => selected = x));
        surface.SetViewport(new(200, 30));
        surface.UpdateLayout();
        Assert.True(surface.TryFocus(surface.RootElement));
        surface.Dispatch(new UiKeyInput(Key.ArrowDown, true));
        surface.Dispatch(new UiKeyInput(Key.ArrowDown, false));
        UiSurface popup = host.Popup!;
        popup.SetViewport(new(240, 160));
        popup.UpdateLayout();
        popup.Dispatch(new UiPointerInput(0, UiPointerPhase.Down, new(5, 5)));
        popup.Dispatch(new UiPointerInput(0, UiPointerPhase.Up, new(5, 5)));
        Assert.Equal("Alpha", selected);
        Assert.False(Assert.IsType<AutocompleteElement>(surface.RootElement).IsExpanded);
    }

    /// <summary>User candidate selection publishes one text update before selection.</summary>
    [Fact]
    public void SelectionNotifiesTextExactlyOnceBeforeSelected()
    {
        var events = new List<string>();
        using var surface = new UiSurface(Autocomplete(width: 200, height: 30, candidates: new[] { "Alpha" }, popupHost: new Host(), itemTemplate: _ => SizedBox(height: 20), onTextChanged: x => events.Add("text:" + x.Text), onSelected: x => events.Add("selected:" + x)));
        Focus(surface);
        Press(surface, Key.ArrowDown);
        Press(surface, Key.Enter);
        Press(surface, Key.Enter);
        Assert.Equal(new[] { "text:Alpha", "selected:Alpha" }, events);
        AutocompleteElement editor = Assert.IsType<AutocompleteElement>(surface.RootElement);
        Lumyte.TextEditing.TextDocumentChange change = Assert.Single(editor.Document.DrainChanges(), x => x.CommittedTextChanged);
        Assert.Equal(Lumyte.TextEditing.TextEditOrigin.Keyboard, change.Origin);
    }

    /// <summary>Unmounting from a text callback prevents a stale selection callback.</summary>
    [Fact]
    public void TextCallbackCanUnmountSelectionOwner()
    {
        UiSurface? surface = null;
        int selected = 0;
        using UiSurface owner = surface = new UiSurface(Autocomplete(width: 200, height: 30, candidates: new[] { "Alpha" }, popupHost: new Host(), itemTemplate: _ => SizedBox(height: 20), onTextChanged: _ => surface!.Dispose(), onSelected: _ => selected++));
        Focus(owner);
        Press(owner, Key.ArrowDown);
        owner.Dispatch(new UiKeyInput(Key.Enter, true));
        Assert.Equal(0, selected);
    }

    /// <summary>Caller array mutation cannot change the adopted candidate model.</summary>
    [Fact]
    public void CandidateSnapshotAndArrowSelectionArePublished()
    {
        string[] candidates = ["Alpha", "Beta"];
        var host = new PointerHost();
        using var surface = new UiSurface(Autocomplete(width: 200, height: 30, candidates: candidates, popupHost: host, itemTemplate: _ => SizedBox(height: 20)));
        Focus(surface);
        candidates[0] = "Mutated";
        Press(surface, Key.ArrowDown);
        UiSurface popup = host.Popup!;
        popup.SetViewport(new(240, 160));
        popup.UpdateLayout();
        Assert.Equal("candidate:Alpha", popup.CaptureAutomationSnapshot().Nodes.Single(x => x.Role == UiRole.ListBox).SelectedKey);
        Press(surface, Key.ArrowDown);
        popup.UpdateLayout();
        UiAutomationSnapshot snapshot = popup.CaptureAutomationSnapshot();
        Assert.Equal("candidate:Beta", snapshot.Nodes.Single(x => x.Role == UiRole.ListBox).SelectedKey);
        Assert.True(snapshot.Nodes.Single(x => x.OptionKey == "candidate:Beta").IsSelected);
        Assert.False(snapshot.Nodes.Single(x => x.OptionKey == "candidate:Alpha").IsSelected);
        Assert.Equal(new[] { "Alpha", "Beta" }, Assert.IsType<AutocompleteElement>(surface.RootElement).Suggestions);
    }

    /// <summary>Read-only and composing inputs never open or accept suggestions.</summary>
    /// <param name="readOnly">Whether to prohibit edits instead of composing.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReadOnlyAndCompositionDoNotSelect(bool readOnly)
    {
        int selected = 0;
        using var surface = new UiSurface(Autocomplete(width: 200, height: 30, isReadOnly: readOnly, candidates: new[] { "Alpha" }, popupHost: new Host(), itemTemplate: _ => SizedBox(height: 20), onSelected: _ => selected++));
        Focus(surface);
        AutocompleteElement editor = Assert.IsType<AutocompleteElement>(surface.RootElement);
        if (!readOnly)
        {
            using Lumyte.TextEditing.TextDocumentTransaction edit = editor.Document.BeginEdit(Lumyte.TextEditing.TextEditOrigin.Platform);
            edit.SetComposition(new(Guid.NewGuid(), new(0, 0), []));
            edit.Commit();
        }

        Press(surface, Key.ArrowDown);
        Press(surface, Key.Enter);
        Assert.False(editor.IsExpanded);
        Assert.Equal(0, selected);
        Assert.Equal(string.Empty, editor.Document.CaptureSnapshot().CommittedText);
    }

    /// <summary>Same-declaration preparation does not cancel an open popup.</summary>
    [Fact]
    public void SameDeclarationRefreshPreservesPopup()
    {
        using var surface = new UiSurface(Autocomplete(width: 200, height: 30, candidates: new[] { "Alpha" }, popupHost: new Host(), itemTemplate: _ => SizedBox(height: 20)));
        Focus(surface);
        Press(surface, Key.ArrowDown);
        AutocompleteElement editor = Assert.IsType<AutocompleteElement>(surface.RootElement);
        surface.Rebuild(editor.Widget);
        surface.UpdateLayout();
        Assert.Same(editor, surface.RootElement);
        Assert.True(editor.IsExpanded);
    }

    /// <summary>Reentrant selection cannot recursively publish another text callback.</summary>
    [Fact]
    public void ReentrantSelectionDoesNotPublishStaleCallbacks()
    {
        UiSurface? surface = null;
        int textChanges = 0;
        int selections = 0;
        Action<Lumyte.UI.TextEditing.UiTextChange> onTextChanged = _ =>
        {
            textChanges++;
            Press(surface!, Key.ArrowDown);
            Press(surface!, Key.Enter);
        };
        using UiSurface owner = surface = new UiSurface(Autocomplete(width: 200, height: 30, candidates: new[] { "Alpha" }, popupHost: new Host(), itemTemplate: _ => SizedBox(height: 20), onTextChanged: onTextChanged, onSelected: _ => selections++));
        Focus(owner);
        Press(owner, Key.ArrowDown);
        Press(owner, Key.Enter);
        Assert.Equal(1, textChanges);
        Assert.Equal(0, selections);
    }

    /// <summary>Composition started with an open popup blocks pointer commits.</summary>
    [Fact]
    public void OpenPopupCannotCommitWhileComposing()
    {
        var host = new PointerHost();
        int selected = 0;
        using var surface = new UiSurface(Autocomplete(width: 200, height: 30, candidates: new[] { "Alpha" }, popupHost: host, itemTemplate: _ => SizedBox(height: 20), onSelected: _ => selected++));
        Focus(surface);
        Press(surface, Key.ArrowDown);
        AutocompleteElement editor = Assert.IsType<AutocompleteElement>(surface.RootElement);
        using (Lumyte.TextEditing.TextDocumentTransaction edit = editor.Document.BeginEdit(Lumyte.TextEditing.TextEditOrigin.Platform))
        {
            edit.SetComposition(new(Guid.NewGuid(), new(0, 0), []));
            edit.Commit();
        }

        UiSurface popup = host.Popup!;
        popup.SetViewport(new(240, 160));
        popup.UpdateLayout();
        popup.Dispatch(new UiPointerInput(0, UiPointerPhase.Down, new(5, 5)));
        popup.Dispatch(new UiPointerInput(0, UiPointerPhase.Up, new(5, 5)));
        Assert.Equal(0, selected);
        Assert.NotNull(editor.Document.CaptureSnapshot().Composition);
    }

    /// <summary>Empty candidates have valid internal option keys and remain selectable.</summary>
    [Fact]
    public void EmptyCandidateCanBeSelected()
    {
        var host = new PointerHost();
        string? selected = null;
        using var surface = new UiSurface(Autocomplete(width: 200, height: 30, candidates: new[] { string.Empty }, popupHost: host, itemTemplate: _ => SizedBox(height: 20), onSelected: value => selected = value));
        Focus(surface);
        Press(surface, Key.ArrowDown);
        UiSurface popup = host.Popup!;
        popup.SetViewport(new(240, 160));
        popup.UpdateLayout();
        popup.Dispatch(new UiPointerInput(0, UiPointerPhase.Down, new(5, 5)));
        popup.Dispatch(new UiPointerInput(0, UiPointerPhase.Up, new(5, 5)));
        Assert.Equal(string.Empty, selected);
    }

    /// <summary>A request closed synchronously during Open is never resurrected.</summary>
    [Fact]
    public void SynchronouslyClosedPopupIsReleased()
    {
        var host = new ReentrantHost { DuringOpen = (_, closed) => closed() };
        using var surface = new UiSurface(Autocomplete(width: 200, height: 30, candidates: new[] { "Alpha" }, popupHost: host, itemTemplate: _ => SizedBox(height: 20)));
        Focus(surface);
        Press(surface, Key.ArrowDown);
        Assert.False(Assert.IsType<AutocompleteElement>(surface.RootElement).IsExpanded);
        Assert.Equal(1, Assert.Single(host.Requests).Disposals);
    }

    /// <summary>Unmount during Open releases the returned request rather than leaking it.</summary>
    [Fact]
    public void PopupOpenedDuringUnmountIsReleased()
    {
        var host = new ReentrantHost { DuringOpen = (anchor, _) => anchor.Surface!.Dispose() };
        using var surface = new UiSurface(Autocomplete(width: 200, height: 30, candidates: new[] { "Alpha" }, popupHost: host, itemTemplate: _ => SizedBox(height: 20)));
        Focus(surface);
        surface.Dispatch(new UiKeyInput(Key.ArrowDown, true));
        Assert.Equal(1, Assert.Single(host.Requests).Disposals);
    }

    /// <summary>A reentrant newer request survives when the outer Open returns.</summary>
    [Fact]
    public void ReentrantOpenRetainsOnlyNewestRequest()
    {
        var host = new ReentrantHost();
        host.DuringOpen = (anchor, _) => Press(anchor.Surface!, Key.ArrowUp);
        using var surface = new UiSurface(Autocomplete(width: 200, height: 30, candidates: new[] { "Alpha" }, popupHost: host, itemTemplate: _ => SizedBox(height: 20)));
        Focus(surface);
        Press(surface, Key.ArrowDown);
        Assert.True(Assert.IsType<AutocompleteElement>(surface.RootElement).IsExpanded);
        Assert.Equal(1, host.Requests[0].Disposals);
        Assert.Equal(0, host.Requests[1].Disposals);
        Press(surface, Key.Escape);
        Assert.False(Assert.IsType<AutocompleteElement>(surface.RootElement).IsExpanded);
        Assert.Equal(1, host.Requests[1].Disposals);
    }

    private static void Focus(UiSurface surface)
    {
        surface.SetViewport(new(200, 30));
        surface.UpdateLayout();
        Assert.True(surface.TryFocus(surface.RootElement));
    }

    private static void Press(UiSurface surface, Key key)
    {
        surface.Dispatch(new UiKeyInput(key, true));
        surface.Dispatch(new UiKeyInput(key, false));
    }

    private sealed class ReentrantHost : ICollectionPopupHost
    {
        /// <summary>Gets or sets the synchronous first-open callback.</summary>
        public Action<UiElement, Action>? DuringOpen { get; set; }

        /// <summary>Gets all returned leases.</summary>
        public List<Request> Requests { get; } = [];

        public IDisposable Open(UiElement anchor, Vector2 size, Func<Lumyte.UI.Widget> createContent, Action closed)
        {
            var request = new Request(closed);
            Requests.Add(request);
            if (Requests.Count == 1)
            {
                DuringOpen?.Invoke(anchor, closed);
            }

            return request;
        }

        /// <summary>Records release of one popup request.</summary>
        /// <param name="closed">The owner notification.</param>
        public sealed class Request(Action closed) : IDisposable
        {
            /// <summary>Gets the disposal count.</summary>
            public int Disposals { get; private set; }

            /// <inheritdoc/>
            public void Dispose()
            {
                Disposals++;
                closed();
            }
        }
    }

    private sealed class PointerHost : ICollectionPopupHost
    {
        /// <summary>Gets the popup input surface.</summary>
        public UiSurface? Popup { get; private set; }

        /// <inheritdoc/>
        public IDisposable Open(UiElement anchor, Vector2 size, Func<Lumyte.UI.Widget> createContent, Action closed)
        {
            Popup = new UiSurface(createContent());
            return new Request(() =>
            {
                Popup.Dispose();
                closed();
            });
        }

        private sealed class Request(Action close) : IDisposable
        {
            /// <inheritdoc/>
            public void Dispose() => close();
        }
    }

    private sealed class Host : ICollectionPopupHost
    {
        /// <summary>Gets the number of released requests.</summary>
        public int Closed { get; private set; }

        /// <inheritdoc/>
        public IDisposable Open(UiElement anchor, Vector2 size, Func<Lumyte.UI.Widget> createContent, Action closed)
        {
            _ = createContent();
            return new Lease(() =>
            {
                Closed++;
                closed();
            });
        }

        private sealed class Lease(Action close) : IDisposable
        {
            /// <inheritdoc/>
            public void Dispose() => close();
        }
    }
}
