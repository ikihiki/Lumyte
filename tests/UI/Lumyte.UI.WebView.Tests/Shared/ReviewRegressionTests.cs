using System.Reflection;

namespace Lumyte.UI.WebView.Tests;

/// <summary>Deterministic fake-engine regressions for review-reported ownership failures.</summary>
public sealed partial class ReviewRegressionTests
{
    private static UiWebViewSession Session() => new(new("https://example.invalid/"), () => { }, _ => { });

    private static Action[] PixelSubscribers(UiWebViewSession session) =>
        ((Action?)typeof(UiWebViewSession).GetField("PixelsChanged", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(session))?.GetInvocationList().Cast<Action>().ToArray() ?? [];
}
