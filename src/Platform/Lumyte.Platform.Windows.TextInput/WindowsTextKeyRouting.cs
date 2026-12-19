using Lumyte.Input.Abstractions;

namespace Lumyte.Platform.Windows.TextInput;

/// <summary>Classifies UI keys only after the platform keystroke manager declined them.</summary>
internal static class WindowsTextKeyRouting
{
    internal static bool ShouldRoute(Key key, bool control, bool composing) =>
        key is Key.Tab or Key.Enter or Key.Escape
        || (!composing && key is Key.ArrowUp or Key.ArrowDown)
        || (control && key is Key.C or Key.X or Key.V);
}
