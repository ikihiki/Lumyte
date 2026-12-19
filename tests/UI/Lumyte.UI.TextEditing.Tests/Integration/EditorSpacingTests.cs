using Lumyte.TextEditing;
using Xunit;

namespace Lumyte.UI.TextEditing.Tests;

/// <summary>Checks inset editor scrolling with actual immutable Parley layout and the existing input connection.</summary>
public sealed partial class ConnectionTests
{
    /// <summary>Wrapped lines and platform geometry use the same inner viewport after vertical scrolling.</summary>
    [Fact]
    public void PaddedMultilineScrollKeepsCaretInsideInnerViewport()
    {
        using var engine = new Lumyte.Graphics.Text.Parley.ParleyTextEngine2D();
        using Stream font = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fonts/DejaVuSans.ttf"));
        string family = engine.AddFont(font);
        var provider = new Parley.ParleyUiTextLayoutProvider(engine, new() { FontFamily = family, FontSize = 20 });
        var declaration = new Compose.Definitions.TextArea
        {
            Text = string.Join("\n", Enumerable.Repeat("wrapped editor content", 20)),
            Style = new() { ContentPaddingHorizontal = 10, ContentPaddingVertical = 6, CenterSingleLine = true },
        };
        using var fixture = new Fixture(textEditor: declaration, layoutProvider: provider);
        fixture.Source.Size = new(150, 60);
        fixture.Surface.TryFocus(fixture.Editor);
        fixture.Pump();
        using (TextDocumentTransaction edit = fixture.Document.BeginEdit(TextEditOrigin.Application))
        {
            int end = fixture.Document.CaptureSnapshot().Text.Length;
            edit.SetSelection(new(end, end));
            edit.Commit();
        }

        fixture.Pump();
        Assert.True(fixture.Editor.VerticalOffset > 60);
        Assert.Equal(10, fixture.Editor.TextViewport.X);
        Assert.Equal(6, fixture.Editor.TextViewport.Y);
        Assert.Equal(130, fixture.Editor.TextViewport.Width);
        Assert.Equal(48, fixture.Editor.TextViewport.Height);
        Assert.Equal(6 - fixture.Editor.VerticalOffset, fixture.Editor.TextOrigin.Y);
        Lumyte.Platform.TextInput.Abstractions.TextInputGeometry geometry = fixture.Connection.Geometry!;
        Assert.Equal(10, geometry.Viewport.X);
        Assert.Equal(6, geometry.Viewport.Y);
        Assert.Equal(130, geometry.Viewport.Width);
        Assert.Equal(48, geometry.Viewport.Height);
        Assert.InRange(geometry.Caret.X, geometry.Viewport.X, geometry.Viewport.X + geometry.Viewport.Width);
        Assert.InRange(geometry.Caret.Y, geometry.Viewport.Y, geometry.Viewport.Y + geometry.Viewport.Height);
        Assert.True(geometry.Caret.Y + geometry.Caret.Height <= geometry.Viewport.Y + geometry.Viewport.Height + 0.01);
    }
}
