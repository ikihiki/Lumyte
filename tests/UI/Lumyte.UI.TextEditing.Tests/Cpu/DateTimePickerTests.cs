using Lumyte.Input.Abstractions;
using Lumyte.TextEditing;
using Xunit;
using static Lumyte.UI.TextEditing.Compose;

namespace Lumyte.UI.TextEditing.Tests;

/// <summary>Checks actual date and time input owners.</summary>
public sealed class DateTimePickerTests
{
    /// <summary>Leap day selection respects inclusive bounds and commits explicitly.</summary>
    [Fact]
    public void DateSelectionHonorsBoundsAndCommit()
    {
        DateOnly? changed = null;
        DateOnly? committed = null;
        using var surface = new UiSurface(DatePicker(width: 200, height: 30, value: new DateOnly(2024, 2, 28), min: new DateOnly(2024, 2, 28), max: new DateOnly(2024, 2, 29), onChanged: x => changed = x, onCommitted: x => committed = x));
        surface.SetViewport(new(200, 30));
        surface.UpdateLayout();
        Assert.True(surface.TryFocus(surface.RootElement));
        surface.Dispatch(new UiKeyInput(Key.ArrowUp, true));
        Assert.Equal(new DateOnly(2024, 2, 29), changed);
        surface.Dispatch(new UiKeyInput(Key.ArrowUp, true));
        Assert.Equal(new DateOnly(2024, 2, 29), Assert.IsType<DatePickerElement>(surface.RootElement).Value);
        surface.Dispatch(new UiKeyInput(Key.Enter, true));
        Assert.Equal(changed, committed);
    }

    /// <summary>Null is empty and a time selection cannot wrap midnight.</summary>
    [Fact]
    public void TimeSelectionDoesNotWrap()
    {
        using var surface = new UiSurface(TimePicker(width: 200, height: 30, value: new TimeOnly(0, 0)));
        surface.SetViewport(new(200, 30));
        surface.UpdateLayout();
        Assert.True(surface.TryFocus(surface.RootElement));
        surface.Dispatch(new UiKeyInput(Key.ArrowDown, true));
        TimePickerElement editor = Assert.IsType<TimePickerElement>(surface.RootElement);
        Assert.Equal(new TimeOnly(0, 0), editor.Value);
        Assert.Equal("00:00", editor.Document.CaptureSnapshot().CommittedText);
        using var empty = new UiSurface(DatePicker());
        Assert.Equal(string.Empty, Assert.IsType<DatePickerElement>(empty.RootElement).Document.CaptureSnapshot().CommittedText);
    }

    /// <summary>Invalid text stays visible without overwriting the accepted date.</summary>
    [Fact]
    public void InvalidTextAndEscapePreserveAcceptedValue()
    {
        using var surface = new UiSurface(DatePicker(width: 200, height: 30, value: new DateOnly(2024, 1, 1)));
        surface.SetViewport(new(200, 30));
        surface.UpdateLayout();
        Assert.True(surface.TryFocus(surface.RootElement));
        DatePickerElement editor = Assert.IsType<DatePickerElement>(surface.RootElement);
        using (TextDocumentTransaction edit = editor.Document.BeginEdit(TextEditOrigin.Platform))
        {
            edit.Replace(new TextSpan(0, 10), "2024-02-30", new TextSelection(10, 10));
            edit.Commit();
        }

        surface.Dispatch(new UiKeyInput(Key.Enter, true));
        Assert.False(editor.IsValid);
        Assert.Equal(new DateOnly(2024, 1, 1), editor.Value);
        surface.Dispatch(new UiKeyInput(Key.Escape, true));
        Assert.True(editor.IsValid);
        Assert.Equal("2024-01-01", editor.Document.CaptureSnapshot().CommittedText);
    }

    /// <summary>Invalid declarations fail before admission.</summary>
    [Fact]
    public void RejectsInvertedBounds()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new UiSurface(DatePicker(min: new DateOnly(2025, 1, 1), max: new DateOnly(2024, 1, 1))));
        Assert.Throws<ArgumentOutOfRangeException>(() => new UiSurface(TimePicker(width: 200, height: 30, value: new TimeOnly(9, 0), min: new TimeOnly(10, 0))));
    }

    /// <summary>Absolute bounds never publish unchanged values.</summary>
    [Fact]
    public void AbsoluteBoundsDoNotNotifyDuplicates()
    {
        int changed = 0;
        using var date = new UiSurface(DatePicker(width: 200, height: 30, value: DateOnly.MaxValue, onChanged: _ => changed++));
        Focus(date);
        Press(date, Key.ArrowUp);
        Press(date, Key.ArrowUp);
        using var minimum = new UiSurface(DatePicker(width: 200, height: 30, value: DateOnly.MinValue, onChanged: _ => changed++));
        Focus(minimum);
        Press(minimum, Key.ArrowDown);
        using var time = new UiSurface(TimePicker(width: 200, height: 30, value: new TimeOnly(23, 59), onChanged: _ => changed++));
        Focus(time);
        Press(time, Key.ArrowUp);
        Assert.Equal(0, changed);
    }

    /// <summary>Time declarations reject precision that the editor cannot represent.</summary>
    [Fact]
    public void TimeRequiresMinuteAlignedValuesAndBounds()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new UiSurface(TimePicker(value: new TimeOnly(10, 30, 1))));
        Assert.Throws<ArgumentOutOfRangeException>(() => new UiSurface(TimePicker(min: new TimeOnly(0, 0).Add(TimeSpan.FromTicks(1)))));
        Assert.Throws<ArgumentOutOfRangeException>(() => new UiSurface(TimePicker(max: TimeOnly.MaxValue)));
        using var surface = new UiSurface(TimePicker(value: new TimeOnly(23, 59)));
        Assert.Equal(new TimeOnly(23, 59), Assert.IsType<TimePickerElement>(surface.RootElement).Value);
    }

    /// <summary>Held Enter commits only its first key-down.</summary>
    /// <param name="time">Whether to use a time instead of date.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EnterRepeatDoesNotCommit(bool time)
    {
        int committed = 0;
        using var surface = new UiSurface(time ? TimePicker(width: 200, height: 30, onCommitted: _ => committed++) : DatePicker(width: 200, height: 30, onCommitted: _ => committed++));
        Focus(surface);
        surface.Dispatch(new UiKeyInput(Key.Enter, true));
        surface.Dispatch(new UiKeyInput(Key.Enter, true, IsRepeat: true));
        surface.Dispatch(new UiKeyInput(Key.Enter, false));
        Assert.Equal(1, committed);
    }

    /// <summary>Read-only and IME composition block typed selection and commits.</summary>
    /// <param name="time">Whether to use a time instead of date.</param>
    /// <param name="readOnly">Whether to make the editor read-only instead of composing.</param>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ReadOnlyAndCompositionDoNotCommit(bool time, bool readOnly)
    {
        int committed = 0;
        int changed = 0;
        using var surface = new UiSurface(time ? TimePicker(width: 200, height: 30, isReadOnly: readOnly, onChanged: _ => changed++, onCommitted: _ => committed++) : DatePicker(width: 200, height: 30, isReadOnly: readOnly, onChanged: _ => changed++, onCommitted: _ => committed++));
        Focus(surface);
        TextBoxElement editor = Assert.IsAssignableFrom<TextBoxElement>(surface.RootElement);
        if (!readOnly)
        {
            using Lumyte.TextEditing.TextDocumentTransaction edit = editor.Document.BeginEdit(TextEditOrigin.Platform);
            edit.SetComposition(new(Guid.NewGuid(), new(0, 0), []));
            edit.Commit();
        }

        Press(surface, Key.ArrowUp);
        Press(surface, Key.Enter);
        Press(surface, Key.Escape);
        Assert.Equal(0, committed);
        Assert.Equal(0, changed);
        if (!readOnly)
        {
            Assert.NotNull(editor.Document.CaptureSnapshot().Composition);
        }
    }

    /// <summary>Refresh with the adopted declaration preserves accepted runtime values.</summary>
    /// <param name="time">Whether to use a time instead of date.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SameDeclarationRefreshPreservesAcceptedValue(bool time)
    {
        using var surface = new UiSurface(time ? TimePicker(width: 200, height: 30) : DatePicker(width: 200, height: 30));
        Focus(surface);
        Press(surface, Key.ArrowUp);
        TextBoxElement editor = Assert.IsAssignableFrom<TextBoxElement>(surface.RootElement);
        string accepted = editor.Document.CaptureSnapshot().CommittedText;
        System.Reflection.MethodInfo prepare = editor.GetType().GetMethod("PrepareUpdate", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null, new[] { typeof(Compose.Definitions.TextBox), typeof(UiElementUpdateContext) }, null)!;
        Assert.Null(prepare.Invoke(editor, new object?[] { editor.Widget, null }));
        Assert.Equal(accepted, editor.Document.CaptureSnapshot().CommittedText);
        Assert.NotEqual(string.Empty, accepted);
    }

    /// <summary>A typed change callback may unmount the editor without a later commit.</summary>
    /// <param name="time">Whether to use a time instead of date.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ValueCallbackCanUnmountBeforeCommit(bool time)
    {
        UiSurface? surface = null;
        int commits = 0;
        using UiSurface owner = surface = new UiSurface(time ? TimePicker(width: 200, height: 30, onChanged: _ => surface!.Dispose(), onCommitted: _ => commits++) : DatePicker(width: 200, height: 30, onChanged: _ => surface!.Dispose(), onCommitted: _ => commits++));
        Focus(owner);
        TextBoxElement editor = Assert.IsAssignableFrom<TextBoxElement>(owner.RootElement);
        TextEditingCommands.ReplaceAll(editor.Document, time ? "10:30" : "2024-02-29", TextEditOrigin.Keyboard);
        owner.Dispatch(new UiKeyInput(Key.Enter, true));
        Assert.Equal(0, commits);
    }

    private static void Focus(UiSurface surface)
    {
        surface.SetViewport(new(200, 30));
        surface.UpdateLayout();
        Assert.True(surface.TryFocus(surface.RootElement));
    }

    private static void Press(UiSurface surface, Key key)
    {
        surface.Dispatch(new UiKeyInput(key, true));
        surface.Dispatch(new UiKeyInput(key, false));
    }
}
