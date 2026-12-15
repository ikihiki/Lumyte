namespace Lumyte.UI.TextEditing.Tests;

/// <summary>Checks surface-wide text input registrations release their borrowed handlers.</summary>
public sealed partial class InputScopeTests
{
    private sealed class Handler : IUiTextInputHandler
    {
        internal int Calls { get; private set; }

        public UiInputResult HandleInput(TextBoxElement editor, in UiInputContext context)
        {
            Calls++;
            return UiInputResult.Unhandled;
        }

        public void OnPointerCaptureChanged(TextBoxElement editor, UiPointerCaptureState state)
        {
        }
    }
}
