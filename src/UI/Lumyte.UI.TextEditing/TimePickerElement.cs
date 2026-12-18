using System.Globalization;
using Lumyte.Input.Abstractions;
using Lumyte.TextEditing;

namespace Lumyte.UI.TextEditing;

/// <summary>Owns the editable buffer and the last valid TimeOnly value.</summary>
/// <param name="widget">The declaration.</param>
public sealed class TimePickerElement(Compose.Definitions.TimePicker widget) : TextBoxElement(widget)
{
    /// <summary>Gets the last valid value.</summary>
    public TimeOnly? Value { get; private set; } = widget.Value;

    /// <summary>Gets a value indicating whether the buffer is valid.</summary>
    public bool IsValid { get; private set; } = true;

    /// <inheritdoc/>
    protected override string DeclaredText => Format(Configuration.Value);

    private Compose.Definitions.TimePicker Configuration => (Compose.Definitions.TimePicker)Widget;

    /// <inheritdoc/>
    protected override Action? PrepareUpdate(Compose.Definitions.TextBox next, UiElementUpdateContext context)
    {
        Action? textUpdate = base.PrepareUpdate(next, context);
        if (ReferenceEquals(next, Widget))
        {
            return textUpdate;
        }

        context.CancelInput();
        return () =>
        {
            textUpdate?.Invoke();
            Value = ((Compose.Definitions.TimePicker)next).Value;
            IsValid = true;
        };
    }

    /// <inheritdoc/>
    protected override void OnCommittedTextChanged(UiTextChange change)
    {
        Compose.Definitions.TimePicker declaration = Configuration;
        if (Document.CaptureSnapshot().Composition is null)
        {
            Accept(change.Text);
        }

        if (IsMounted && ReferenceEquals(declaration, Widget) && Document.CaptureSnapshot().Revision == change.Revision)
        {
            base.OnCommittedTextChanged(change);
        }
    }

    /// <inheritdoc/>
    protected override UiInputResult OnInput(in UiInputContext context)
    {
        if (context.IsFocused && !Widget.IsReadOnly && context.Input is UiKeyInput { IsDown: true } key && Document.CaptureSnapshot().Composition is null)
        {
            if (key.Key == Key.Escape)
            {
                Restore();
                return UiInputResult.Handled;
            }

            if (key.Key == Key.Enter)
            {
                if (key.IsRepeat)
                {
                    return UiInputResult.Handled;
                }

                Compose.Definitions.TimePicker declaration = Configuration;
                TextDocumentSnapshot snapshot = Document.CaptureSnapshot();
                Accept(snapshot.CommittedText);
                if (IsMounted && ReferenceEquals(declaration, Widget) && Document.CaptureSnapshot().Revision == snapshot.Revision && IsValid)
                {
                    Restore();
                    Configuration.OnCommitted?.Invoke(Value);
                }

                return UiInputResult.Handled;
            }

            if (key.Modifiers == UiModifiers.None && key.Key is Key.ArrowUp or Key.ArrowDown)
            {
                TimeOnly current = Value ?? Configuration.Min;
                TimeOnly next;
                try
                {
                    next = current.AddMinutes(key.Key == Key.ArrowUp ? 1 : -1);
                }
                catch (ArgumentOutOfRangeException)
                {
                    next = current;
                }

                if (next >= Configuration.Min && next <= Configuration.Max && Value != next && (key.Key == Key.ArrowUp ? next >= current : next <= current))
                {
                    Value = next;
                    Restore();
                    Configuration.OnChanged?.Invoke(Value);
                }

                return UiInputResult.Handled;
            }
        }

        return base.OnInput(in context);
    }

    private static string Format(TimeOnly? value) => value?.ToString("HH:mm", CultureInfo.InvariantCulture) ?? string.Empty;

    private void Accept(string text)
    {
        TimeOnly? next = null;
        IsValid = text.Length == 0 || (TimeOnly.TryParseExact(text, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out TimeOnly parsed) && parsed >= Configuration.Min && parsed <= Configuration.Max);
        if (!IsValid)
        {
            return;
        }

        if (text.Length != 0)
        {
            next = TimeOnly.ParseExact(text, "HH:mm", CultureInfo.InvariantCulture);
        }

        if (Value != next)
        {
            Value = next;
            Configuration.OnChanged?.Invoke(next);
        }
    }

    private void Restore()
    {
        ReplaceApplicationText(Format(Value));
        IsValid = true;
        DocumentChanged();
    }
}
