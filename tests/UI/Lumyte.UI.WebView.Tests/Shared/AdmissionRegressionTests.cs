using System.Numerics;
using System.Reflection;

namespace Lumyte.UI.WebView.Tests;

/// <summary>Fake-host admission regressions; no native browser is created.</summary>
public sealed partial class AdmissionRegressionTests
{
    private static UiWebViewSession Session(FakeHost host) => new(new("https://example.invalid/"), () => { }, _ => { }) { Host = host };

    private static Delegate? Subscribers(UiWebViewSession session) => (Delegate?)typeof(UiWebViewSession).GetField("PixelsChanged", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(session);

    private sealed class FakeHost : IWebViewHost
    {
        internal UiSurface? ExpectedSurface { get; init; }

        internal bool Visible { get; private set; }

        internal bool Focused { get; private set; }

        internal bool Detached { get; private set; }

        public void ValidateSurface(UiSurface surface)
        {
            if (ExpectedSurface is not null && !ReferenceEquals(ExpectedSurface, surface))
            {
                throw new InvalidOperationException("fake-foreign-surface");
            }
        }

        public void Viewport(Vector2 logicalSize, bool visible) => Visible = visible;

        public void Input(UiInput input, Vector2? localPosition)
        {
        }

        public void Focus(bool focused) => Focused = focused;

        public void Detach() => Detached = true;
    }
}
