namespace Lumyte.UI.Collections;

/// <summary>Internal editor used by composed search and tag inputs.</summary>
internal sealed class MediumTextEditor : TextEditing.Compose.Definitions.TextBox
{
    internal object? Owner { get; init; }

    internal Action<MediumTextEditorElement>? Submitted { get; init; }

    internal Action<MediumTextEditorElement>? EmptyBackspace { get; init; }

    protected override UiElement CreateElement() => new MediumTextEditorElement(this);
}
