using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Xunit;

namespace Lumyte.UI.TextEditing.Tests;

/// <summary>Checks shared editor insets through actual pointer and input geometry paths.</summary>
public sealed partial class ConnectionTests
{
    /// <summary>All editor types center one line while multiline text remains top aligned.</summary>
    /// <param name="kind">The concrete editor kind.</param>
    [Theory]
    [InlineData("text")]
    [InlineData("area")]
    [InlineData("password")]
    [InlineData("numeric")]
    [InlineData("date")]
    [InlineData("time")]
    [InlineData("autocomplete")]
    public void EditorInsetsSharePaintAndImeCoordinates(string kind)
    {
        Compose.Definitions.TextBox declaration = kind switch
        {
            "area" => new Compose.Definitions.TextArea(),
            "password" => new Compose.Definitions.PasswordBox(),
            "numeric" => new Compose.Definitions.NumericBox(),
            "date" => new Compose.Definitions.DatePicker(),
            "time" => new Compose.Definitions.TimePicker(),
            "autocomplete" => new Collections.Compose.Definitions.Autocomplete { PopupHost = new SpacingPopupHost(), ItemTemplate = _ => CoreCompose.SizedBox(height: 20) },
            _ => new Compose.Definitions.TextBox(),
        };
        declaration.Width = 160;
        declaration.Height = 40;
        declaration.Style = new() { ContentPaddingHorizontal = 10, ContentPaddingVertical = 6, CenterSingleLine = true };
        using var fixture = new Fixture(textEditor: declaration);
        fixture.Source.Size = new(160, 40);
        fixture.Pump();
        fixture.Surface.TryFocus(fixture.Editor);
        fixture.Pump();
        Assert.Equal(new Rect2D(10, 6, 140, 28), fixture.Editor.TextViewport);
        Assert.Equal(new Vector2(10, kind == "area" ? 6 : 10), fixture.Editor.TextOrigin);
        Assert.Equal(fixture.Editor.TextOrigin.X, fixture.Connection.Geometry!.Caret.X);
        Assert.Equal(fixture.Editor.TextOrigin.Y, fixture.Connection.Geometry.Caret.Y);
        Assert.Equal(10, fixture.Connection.Geometry.Viewport.X);
        Assert.Equal(6, fixture.Connection.Geometry.Viewport.Y);
        Assert.Equal(140, fixture.Connection.Geometry.Viewport.Width);
        Assert.Equal(28, fixture.Connection.Geometry.Viewport.Height);
    }

    /// <summary>Pointer coordinates remove the same inset and optional body decoration as painting.</summary>
    /// <param name="decorated">Whether the widget has an additional external body inset.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PaddedEditorPointerSelectionMatchesText(bool decorated)
    {
        var declaration = new Compose.Definitions.TextBox
        {
            Text = "abcdef",
            Width = 160,
            Height = 40,
            Style = new() { ContentPaddingHorizontal = 10, ContentPaddingVertical = 6, CenterSingleLine = true },
        };
        using var fixture = new Fixture(textEditor: declaration, decorated: decorated);
        fixture.Surface.TryFocus(fixture.Editor);
        fixture.Pump();
        Vector2 body = new(fixture.Editor.ContentBounds.X, fixture.Editor.ContentBounds.Y);
        Vector2 pointer = body + fixture.Editor.TextOrigin + new Vector2(20, 10);
        fixture.Surface.Dispatch(new UiPointerInput(42, UiPointerPhase.Down, pointer));
        fixture.Surface.Dispatch(new UiPointerInput(42, UiPointerPhase.Up, pointer));
        fixture.Pump();
        Assert.Equal(2, fixture.Document.CaptureSnapshot().Selection.Active);
        Assert.Equal(body.X + fixture.Editor.TextOrigin.X + 16, fixture.Connection.Geometry!.Caret.X);
        Assert.Equal(body.Y + fixture.Editor.TextOrigin.Y, fixture.Connection.Geometry.Caret.Y);
    }

    /// <summary>Small single-line heights reduce vertical padding before clipping a line that fits.</summary>
    [Fact]
    public void SmallEditorRetainsWholeCenteredLine()
    {
        using var fixture = new Fixture(textEditor: new Compose.Definitions.TextBox
        {
            Width = 100,
            Height = 24,
            Style = new() { ContentPaddingHorizontal = 10, ContentPaddingVertical = 6, CenterSingleLine = true },
        });
        fixture.Source.Size = new(100, 24);
        fixture.Pump();
        Assert.Equal(new Rect2D(10, 2, 80, 20), fixture.Editor.TextViewport);
        Assert.Equal(new Vector2(10, 2), fixture.Editor.TextOrigin);
    }

    /// <summary>The explicit compatibility theme preserves top-left editor coordinates.</summary>
    [Fact]
    public void LegacyEditorHasNoImplicitInsets()
    {
        var declaration = new Compose.Definitions.TextBox { Width = 160, Height = 40 };
        Lumyte.UI.Styling.UiThemeContext.Provide(Lumyte.UI.Styling.LegacyThemes.Light, declaration);
        using var fixture = new Fixture(textEditor: declaration);
        fixture.Source.Size = new(160, 40);
        fixture.Pump();
        Assert.Equal(new Rect2D(0, 0, 160, 40), fixture.Editor.TextViewport);
        Assert.Equal(Vector2.Zero, fixture.Editor.TextOrigin);
    }

    /// <summary>Resizing a focused editor changes its center and IME geometry without replacing its session.</summary>
    [Fact]
    public void CenteredEditorResizePreservesDocumentAndFocus()
    {
        using var fixture = new Fixture(textEditor: new Compose.Definitions.TextBox
        {
            Text = "text",
            Style = new() { ContentPaddingHorizontal = 10, ContentPaddingVertical = 6, CenterSingleLine = true },
        });
        fixture.Source.Size = new(160, 40);
        fixture.Surface.TryFocus(fixture.Editor);
        fixture.Pump();
        Lumyte.TextEditing.TextDocument document = fixture.Document;
        ulong revision = document.CaptureSnapshot().Revision;
        int leases = fixture.Service.Acquisitions;
        float before = fixture.Connection.Geometry!.Caret.Y;
        fixture.Source.Size = new(160, 80);
        fixture.Pump();
        Assert.Equal(new Vector2(10, 30), fixture.Editor.TextOrigin);
        Assert.Equal(before + 20, fixture.Connection.Geometry!.Caret.Y);
        Assert.Same(document, fixture.Editor.Document);
        Assert.Equal(revision, document.CaptureSnapshot().Revision);
        Assert.Same(fixture.Editor, fixture.Surface.FocusedElement);
        Assert.Equal(leases, fixture.Service.Acquisitions);
    }

    /// <summary>A preview without a platform input host still places and extends its caret through touch.</summary>
    /// <param name="readOnly">Whether text mutation is disabled.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HostlessTouchPlacesCaretAndExtendsSelection(bool readOnly)
    {
        var declaration = new Compose.Definitions.TextBox { Text = "abcdef", IsReadOnly = readOnly };
        using var surface = new UiSurface(UiEditorTextContext.Provide(new LayoutProvider(), declaration));
        surface.SetViewport(new(160, 40));
        surface.UpdateLayout();
        TextBoxElement editor = Assert.IsType<TextBoxElement>(surface.RootElement);
        Vector2 from = editor.TextOrigin + new Vector2(17, 10);
        Vector2 to = editor.TextOrigin + new Vector2(41, 10);
        surface.Dispatch(new UiPointerInput(31, UiPointerPhase.Down, from) { Device = UiPointerDevice.Touch });
        Assert.Same(editor, surface.FocusedElement);
        Assert.Equal(2, editor.Document.CaptureSnapshot().Selection.Active);
        surface.Dispatch(new UiPointerInput(31, UiPointerPhase.Move, to) { Device = UiPointerDevice.Touch });
        surface.Dispatch(new UiPointerInput(31, UiPointerPhase.Up, to) { Device = UiPointerDevice.Touch });
        Assert.Equal(2, editor.Document.CaptureSnapshot().Selection.Anchor);
        Assert.Equal(5, editor.Document.CaptureSnapshot().Selection.Active);
        Assert.Equal("abcdef", editor.Document.CaptureSnapshot().Text);
        surface.Dispatch(new UiPointerInput(31, UiPointerPhase.Move, from) { Device = UiPointerDevice.Touch });
        Assert.Equal(5, editor.Document.CaptureSnapshot().Selection.Active);
    }

    private sealed class SpacingPopupHost : Collections.ICollectionPopupHost
    {
        public IDisposable Open(UiElement anchor, Vector2 size, Func<Widget> createContent, Action closed) =>
            throw new InvalidOperationException("No suggestions are available in this spacing fixture.");
    }
}
