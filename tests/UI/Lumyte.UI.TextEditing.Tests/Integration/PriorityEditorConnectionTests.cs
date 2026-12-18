using Lumyte.Input.Abstractions;
using Lumyte.Platform.Abstractions;
using Lumyte.TextEditing;
using Lumyte.UI.SampleSupport;
using Lumyte.UI.TextEditing.Automation;
using Xunit;

namespace Lumyte.UI.TextEditing.Tests;

/// <summary>Exercises specialized editors through the real input connection.</summary>
public sealed partial class ConnectionTests
{
    /// <summary>Scrolled text keeps its unscrolled clip while the caret remains visible.</summary>
    [Fact]
    public void MultilineScrollKeepsViewportAtEditorBounds()
    {
        using var engine = new Lumyte.Graphics.Text.Parley.ParleyTextEngine2D();
        using Stream font = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fonts/DejaVuSans.ttf"));
        string family = engine.AddFont(font);
        var provider = new Parley.ParleyUiTextLayoutProvider(engine, new() { FontFamily = family, FontSize = 20 });
        using var fixture = new Fixture(textEditor: new Compose.Definitions.TextArea { Text = string.Join("\n", Enumerable.Repeat("line", 30)), Width = 150, Height = 30 }, layoutProvider: provider);
        fixture.Surface.TryFocus(fixture.Editor);
        fixture.Pump();
        TextEditingCommands.Execute(fixture.Document, fixture.Editor, TextEditCommand.End, false);
        using (TextDocumentTransaction edit = fixture.Document.BeginEdit(TextEditOrigin.Application))
        {
            int end = fixture.Document.CaptureSnapshot().Text.Length;
            edit.SetSelection(new(end, end));
            edit.Commit();
        }

        fixture.Pump();
        Assert.True(fixture.Editor.VerticalOffset > 30);
        Lumyte.Platform.TextInput.Abstractions.TextInputGeometry geometry = fixture.Connection.Geometry!;
        Assert.True(geometry.Viewport.Height > 0);
        Assert.True(geometry.Caret.Y >= geometry.Viewport.Y);
        Assert.True(geometry.Caret.Y < geometry.Viewport.Y + geometry.Viewport.Height);
        Assert.True(geometry.Viewport.Y >= 0);
    }

    /// <summary>Enter inserts a newline only in writable multiline declarations.</summary>
    /// <param name="readOnly">Whether edits are disabled.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TextAreaEnterUsesExistingInputPath(bool readOnly)
    {
        using var fixture = new Fixture(textEditor: new Compose.Definitions.TextArea { IsReadOnly = readOnly });
        fixture.Surface.TryFocus(fixture.Editor);
        fixture.Pump();
        fixture.Surface.Dispatch(new UiKeyInput(Key.Enter, true));
        fixture.Pump();
        Assert.Equal(readOnly ? string.Empty : "\n", fixture.Document.CaptureSnapshot().CommittedText);
    }

    /// <summary>Explicit inspection permission does not allow password reads.</summary>
    /// <returns>The asynchronous check.</returns>
    [Fact]
    public async Task PasswordInspectionIsDeniedAsync()
    {
        using var fixture = new Fixture(textEditor: new Compose.Definitions.PasswordBox { Text = "secret" });
        await using var host = new UiSampleAutomationHost(fixture.Surface, _ => ValueTask.CompletedTask);
        var editing = new UiTextAutomationHost(host, fixture.Connection, allowTextInspection: true);
        Assert.Throws<NotSupportedException>(() => editing.ReadValue(fixture.Surface, fixture.Editor.AutomationId));
        Assert.Null(editing.CaptureImeCandidates(fixture.Surface));
        Assert.Equal("secret", fixture.Document.CaptureSnapshot().CommittedText);
    }

    /// <summary>Neither copying nor cutting exports a password or removes its selection.</summary>
    /// <param name="key">The clipboard shortcut key.</param>
    [Theory]
    [InlineData(Key.C)]
    [InlineData(Key.X)]
    public void PasswordClipboardExportIsDenied(Key key)
    {
        using var clipboard = new ClipboardProbe();
        using var fixture = new Fixture(textEditor: new Compose.Definitions.PasswordBox { Text = "secret" }, clipboard: clipboard);
        fixture.Surface.TryFocus(fixture.Editor);
        fixture.Pump();
        TextEditingCommands.Execute(fixture.Document, fixture.Editor, TextEditCommand.SelectAll, false);
        fixture.Surface.Dispatch(new UiKeyInput(key, true, Modifiers: UiModifiers.Control));
        fixture.Pump();
        Assert.Equal(0, clipboard.Writes);
        Assert.Equal("secret", fixture.Document.CaptureSnapshot().CommittedText);
    }

    private sealed class ClipboardProbe : IClipboard
    {
        public event Action? Changed
        {
            add
            {
            }

            remove
            {
            }
        }

        public ClipboardFeatures Features => ClipboardFeatures.TextRead | ClipboardFeatures.TextWrite;

        public int Writes { get; private set; }

        public ValueTask<string?> GetTextAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult<string?>(null);

        public ValueTask SetTextAsync(string text, CancellationToken cancellationToken = default)
        {
            Writes++;
            return ValueTask.CompletedTask;
        }

        public void Dispose()
        {
        }
    }
}
