namespace Lumyte.Documentation.Signals.Browser;

internal sealed record SignalBrowserState(Dictionary<string, string> Values, SignalActionInfo[] Actions, string[] Log);
