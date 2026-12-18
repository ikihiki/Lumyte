using Lumyte.Documentation.Examples;

namespace Lumyte.Documentation.Signals.Browser;

internal sealed record SignalBrowserState(
    Dictionary<string, string> Values,
    SignalActionInfo[] Actions,
    string[] Log,
    string? Controls,
    InputRange? Range,
    InputAxes? Axes,
    InputToggle? Toggle,
    AudioSnapshot? Audio);
