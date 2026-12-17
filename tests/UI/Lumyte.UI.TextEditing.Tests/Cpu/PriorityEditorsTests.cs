using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.TextEditing;
using Xunit;

namespace Lumyte.UI.TextEditing.Tests;

/// <summary>Checks editor declarations and retained state.</summary>
public sealed class PriorityEditorsTests
{
    /// <summary>Multiline declarations retain their document across controlled updates.</summary>
    [Fact]
    public void TextAreaRetainsDocument()
    {
        Compose.Definitions.TextArea widget = new() { Text = "one\ntwo" };
        using var surface = new UiSurface(widget);
        TextAreaElement element = Assert.IsType<TextAreaElement>(surface.RootElement);
        TextDocument document = element.Document;
        Assert.True(element.AcceptsReturn);
        Assert.True(widget.WrapText);
        Assert.False(element.IsPassword);
        Assert.Equal("one\ntwo", document.CaptureSnapshot().CommittedText);
        Assert.Same(document, element.Document);
    }

    /// <summary>Password editors opt out of clipboard and inspection policy.</summary>
    [Fact]
    public void PasswordRetainsPrivateEditingDocument()
    {
        Compose.Definitions.PasswordBox widget = new() { Text = "secret" };
        using var surface = new UiSurface(widget);
        PasswordBoxElement element = Assert.IsType<PasswordBoxElement>(surface.RootElement);
        Assert.True(element.IsPassword);
        Assert.False(element.AcceptsReturn);
        Assert.Equal("secret", element.Document.CaptureSnapshot().CommittedText);
    }

    /// <summary>Secret text is replaced before a borrowed layout provider sees it.</summary>
    [Fact]
    public void PasswordDoesNotExposeTextToLayoutProvider()
    {
        var provider = new ProbeProvider();
        using var surface = new UiSurface(new Compose.Definitions.PasswordBox { Text = "secret", LayoutProvider = provider });
        surface.SetViewport(new(100, 100));
        Assert.Throws<InvalidOperationException>(() => surface.UpdateLayout());
        Assert.Equal("●●●●●●", provider.Snapshot!.Text);
        Assert.Equal("●●●●●●", provider.Snapshot.CommittedText);
        Assert.Null(provider.Snapshot.Composition);
    }

    /// <summary>Wrapping passes the viewport width instead of single-line infinity.</summary>
    /// <param name="wrap">Whether to wrap lines.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TextAreaUsesConfiguredWrapping(bool wrap)
    {
        var provider = new ProbeProvider();
        using var surface = new UiSurface(new Compose.Definitions.TextArea { Text = "one\ntwo", WrapText = wrap, LayoutProvider = provider });
        surface.SetViewport(new(100, 100));
        Assert.Throws<InvalidOperationException>(() => surface.UpdateLayout());
        Assert.Equal(wrap ? 100 : float.PositiveInfinity, provider.Width);
        Assert.Equal("one\ntwo", provider.Snapshot!.Text);
    }

    /// <summary>Rejected layout revisions do not replace the last published result.</summary>
    [Fact]
    public void LayoutFailurePreservesPreviousResult()
    {
        var provider = new RevisionProvider();
        using var surface = new UiSurface(new Compose.Definitions.TextArea { LayoutProvider = provider });
        surface.SetViewport(new(100, 100));
        surface.UpdateLayout();
        TextAreaElement editor = Assert.IsType<TextAreaElement>(surface.RootElement);
        UiTextLayout? original = editor.CurrentLayout;
        Assert.NotNull(original);
        provider.BadRevision = true;
        TextEditingCommands.ReplaceAll(editor.Document, "changed", TextEditOrigin.Keyboard);
        surface.SetViewport(new(101, 100));
        Assert.Throws<InvalidOperationException>(() => surface.UpdateLayout());
        Assert.Same(original, editor.CurrentLayout);
    }

    private sealed class RevisionProvider : IUiTextLayoutProvider
    {
        /// <summary>Gets or sets a value indicating whether to return a stale revision.</summary>
        public bool BadRevision { get; set; }

        public UiTextLayout CreateLayout(TextDocumentSnapshot document, float maximumWidth) => new EmptyLayout(BadRevision ? document.Revision + 1 : document.Revision);
    }

    private sealed class EmptyLayout(ulong revision) : UiTextLayout
    {
        public override ulong DocumentRevision => revision;

        public override Vector2 Size => new(20, 20);

        public override TextLayout2D Drawing => throw new NotSupportedException();

        public override IReadOnlyList<UiTextCaret> CaretStops => [new(0, TextCaretAffinity.Leading)];

        public override Rect2D GetCaretBounds(UiTextCaret caret) => new(0, 0, 1, 20);

        public override IReadOnlyList<Rect2D> GetRangeBounds(TextSpan range) => [];

        public override UiTextCaret HitTest(Vector2 position) => default;

        public override UiTextCaret MoveCaret(UiTextCaret caret, bool forward) => caret;
    }

    private sealed class ProbeProvider : IUiTextLayoutProvider
    {
        public TextDocumentSnapshot? Snapshot { get; private set; }

        public float Width { get; private set; }

        public UiTextLayout CreateLayout(TextDocumentSnapshot document, float maximumWidth)
        {
            Snapshot = document;
            Width = maximumWidth;
            throw new InvalidOperationException("Probe stops before drawing allocation.");
        }
    }
}
