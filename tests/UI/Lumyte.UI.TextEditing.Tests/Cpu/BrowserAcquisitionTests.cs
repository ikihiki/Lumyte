using Lumyte.Platform.Browser.TextInput;
using Lumyte.TextEditing;
using Xunit;

namespace Lumyte.UI.TextEditing.Tests;

/// <summary>Applies real backend packet logic without a JavaScript runtime.</summary>
public sealed class BrowserAcquisitionTests
{
    /// <summary>TSF-declined vertical keys route only outside active composition.</summary>
    /// <param name="key">The physical key.</param>
    /// <param name="composing">Whether IME composition is active.</param>
    /// <param name="expected">Whether UI delivery is required.</param>
    [Theory]
    [InlineData(Lumyte.Input.Abstractions.Key.ArrowUp, false, true)]
    [InlineData(Lumyte.Input.Abstractions.Key.ArrowDown, false, true)]
    [InlineData(Lumyte.Input.Abstractions.Key.ArrowUp, true, false)]
    [InlineData(Lumyte.Input.Abstractions.Key.ArrowDown, true, false)]
    [InlineData(Lumyte.Input.Abstractions.Key.ArrowLeft, false, false)]
    [InlineData(Lumyte.Input.Abstractions.Key.Enter, false, true)]
    public void WindowsRoutingRespectsComposition(Lumyte.Input.Abstractions.Key key, bool composing, bool expected) =>
        Assert.Equal(expected, Lumyte.Platform.Windows.TextInput.WindowsTextKeyRouting.ShouldRoute(key, false, composing));

    /// <summary>Input and selection acquisition preserve the receiving document newline policy.</summary>
    /// <param name="multiline">Whether the document accepts line breaks.</param>
    /// <param name="kind">The acquired event.</param>
    [Theory]
    [InlineData(true, "input")]
    [InlineData(true, "selection")]
    [InlineData(false, "input")]
    [InlineData(false, "selection")]
    public void PacketUsesDocumentNormalization(bool multiline, string kind)
    {
        var document = new TextDocument("one\ntwo", acceptsReturn: multiline);
        Guid composition = Guid.Empty;
        var packet = new BrowserTextPacket(kind, "session", "1", "1", "one\ntwo!", 8, 8, false, 0, 0, null, false, false, false, false, false, false);
        BrowserTextEdits.Apply(document, packet, ref composition);
        Assert.Equal(multiline ? "one\ntwo!" : "one two!", document.CaptureSnapshot().Text);
        Assert.Equal(8, document.CaptureSnapshot().Selection.Active);
        BrowserTextEdits.Apply(document, packet with { Kind = "selection", Anchor = 4, Active = 4 }, ref composition);
        Assert.Equal(multiline ? "one\ntwo!" : "one two!", document.CaptureSnapshot().Text);
        Assert.Equal(4, document.CaptureSnapshot().Selection.Active);
    }
}
