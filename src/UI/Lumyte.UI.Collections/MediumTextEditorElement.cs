using Lumyte.Input.Abstractions;
using Lumyte.TextEditing;
using Lumyte.UI.TextEditing;

namespace Lumyte.UI.Collections;

internal sealed class MediumTextEditorElement(MediumTextEditor declaration) : TextBoxElement(declaration)
{
    internal static MediumTextEditorElement? Find(UiElement root)
    {
        if (root is MediumTextEditorElement editor)
        {
            return editor.ApplicationTextAdoptionPending ? null : editor;
        }

        foreach (UiElement child in root.Children)
        {
            if (Find(child) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    internal void SetText(string text)
    {
        if (ApplicationTextAdoptionPending || Document.CaptureSnapshot().Composition is not null)
        {
            return;
        }

        string accepted = Document.NormalizeInput(text);
        if (TextEditingCommands.ReplaceAll(Document, accepted, TextEditOrigin.Keyboard))
        {
            ReplaceApplicationText(accepted);
            OnCommittedTextChanged(new(accepted, Document.CaptureSnapshot().Revision, TextEditOrigin.Keyboard));
        }
    }

    protected override Action? PrepareUpdate(TextEditing.Compose.Definitions.TextBox next, UiElementUpdateContext context)
    {
        Action? prepared = base.PrepareUpdate(next, context);
        if (ReferenceEquals(((MediumTextEditor)Widget).Owner, ((MediumTextEditor)next).Owner))
        {
            return prepared;
        }

        if (ApplicationTextAdoptionPending || Document.NormalizeInput(next.Text) != Document.CaptureSnapshot().CommittedText)
        {
            context.CancelInput();
        }

        return () =>
        {
            prepared?.Invoke();
            RequestApplicationTextAdoption();
        };
    }

    protected override UiInputResult OnInput(in UiInputContext context)
    {
        if (context.Input is UiFocusChangedInput)
        {
            return base.OnInput(in context);
        }

        if (ApplicationTextAdoptionPending)
        {
            return UiInputResult.Handled;
        }

        if (context.Input is UiKeyInput key && Document.CaptureSnapshot().Composition is null)
        {
            var current = (MediumTextEditor)Widget;
            if (key.Key == Key.Enter)
            {
                if (key.IsDown)
                {
                    context.CaptureKey();
                    if (!key.IsRepeat)
                    {
                        current.Submitted?.Invoke(this);
                    }
                }

                return UiInputResult.Handled;
            }

            if (key is { Key: Key.Backspace, IsDown: true, IsRepeat: false } && !Widget.IsReadOnly && Document.CaptureSnapshot().Text.Length == 0)
            {
                current.EmptyBackspace?.Invoke(this);
                return UiInputResult.Handled;
            }
        }

        return base.OnInput(in context);
    }
}
