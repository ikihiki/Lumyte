using Lumyte.TextEditing;

namespace Lumyte.UI.TextEditing;

/// <summary>Conceals rendered text and denies clipboard export and diagnostic inspection.</summary>
public sealed class PasswordBoxElement(Compose.Definitions.PasswordBox widget) : TextBoxElement(widget)
{
    /// <inheritdoc/>
    public override bool IsPassword => true;

    /// <inheritdoc/>
    protected override TextDocumentSnapshot LayoutSnapshot(TextDocumentSnapshot snapshot) => snapshot with
    {
        Text = new string('●', snapshot.Text.Length),
        CommittedText = new string('●', snapshot.CommittedText.Length),
        Composition = null,
    };
}
