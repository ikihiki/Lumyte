namespace Lumyte.UI.TextEditing;

/// <summary>Retains multiline editing, wrapping and viewport scrolling.</summary>
public sealed class TextAreaElement(Compose.Definitions.TextArea widget) : TextBoxElement(widget)
{
    /// <inheritdoc/>
    public override bool AcceptsReturn => true;

    /// <inheritdoc/>
    protected override float LayoutMaxWidth => ((Compose.Definitions.TextArea)Widget).WrapText ? ContentSize.X : float.PositiveInfinity;
}
