using System.Globalization;
using Lumyte.Input.Abstractions;
using Lumyte.TextEditing;

namespace Lumyte.UI.TextEditing;

/// <summary>Owns the editable buffer and the last valid DateOnly value.</summary>
/// <param name="widget">The declaration.</param>
public sealed class DatePickerElement(Compose.Definitions.DatePicker widget) : TextBoxElement(widget)
{
    /// <summary>Gets the last valid value.</summary>
    public DateOnly? Value { get; private set; } = widget.Value;

    /// <summary>Gets a value indicating whether the buffer is valid.</summary>
    public bool IsValid { get; private set; } = true;

    /// <inheritdoc/>
    protected override string DeclaredText => Format(Configuration.Value);

    private Compose.Definitions.DatePicker Configuration => (Compose.Definitions.DatePicker)Widget;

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
            Value = ((Compose.Definitions.DatePicker)next).Value;
            IsValid = true;
        };
    }

    /// <inheritdoc/>
    protected override void OnCommittedTextChanged(UiTextChange change)
    {
        Compose.Definitions.DatePicker declaration = Configuration;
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

                Compose.Definitions.DatePicker declaration = Configuration;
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
                DateOnly current = Value ?? Configuration.Min;
                DateOnly next;
                try
                {
                    next = current.AddDays(key.Key == Key.ArrowUp ? 1 : -1);
                }
                catch (ArgumentOutOfRangeException)
                {
                    return UiInputResult.Handled;
                }

                if (next >= Configuration.Min && next <= Configuration.Max && Value != next)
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

    private static string Format(DateOnly? value) => value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty;

    private void Accept(string text)
    {
        DateOnly? next = null;
        IsValid = text.Length == 0 || (DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly parsed) && parsed >= Configuration.Min && parsed <= Configuration.Max);
        if (!IsValid)
        {
            return;
        }

        if (text.Length != 0)
        {
            next = DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture);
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
