using System.Numerics;
using Lumyte.Input.Abstractions;
using Lumyte.UI.Collections;
using Xunit;

namespace Lumyte.UI.TextEditing.Tests;

/// <summary>Checks specialized pickers through the shared text connection.</summary>
public sealed partial class ConnectionTests
{
    /// <summary>Advancing the real connection never echoes a synchronous candidate selection.</summary>
    [Fact]
    public void AutocompleteSelectionDoesNotEchoThroughConnection()
    {
        var notifications = new List<string>();
        var declaration = new Collections.Compose.Definitions.Autocomplete
        {
            Width = 200,
            Height = 30,
            Candidates = new[] { "Alpha", "Beta" },
            PopupHost = new PickerPopupHost(),
            ItemTemplate = _ => Lumyte.UI.Compose.SizedBox(height: 20),
            OnTextChanged = change => notifications.Add("text:" + change.Text),
            OnSelected = value => notifications.Add("selected:" + value),
        };
        using var fixture = new Fixture(textEditor: declaration);
        Assert.True(fixture.Surface.TryFocus(fixture.Editor));
        fixture.Pump();
        fixture.Surface.Dispatch(new UiKeyInput(Key.ArrowDown, true));
        fixture.Surface.Dispatch(new UiKeyInput(Key.ArrowDown, false));
        fixture.Surface.Dispatch(new UiKeyInput(Key.Enter, true));
        fixture.Surface.Dispatch(new UiKeyInput(Key.Enter, false));
        fixture.Pump();
        fixture.Pump();
        Assert.Equal(new[] { "text:Alpha", "selected:Alpha" }, notifications);
        Assert.Equal("Alpha", fixture.Document.CaptureSnapshot().CommittedText);
    }

    private sealed class PickerPopupHost : ICollectionPopupHost
    {
        /// <inheritdoc/>
        public IDisposable Open(UiElement anchor, Vector2 size, Func<Lumyte.UI.Compose.Definitions.Widget> createContent, Action closed)
        {
            _ = createContent();
            return new PopupRequest(closed);
        }

        private sealed class PopupRequest(Action closed) : IDisposable
        {
            private Action? _closed = closed;

            /// <inheritdoc/>
            public void Dispose() => Interlocked.Exchange(ref _closed, null)?.Invoke();
        }
    }
}
