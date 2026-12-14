using System.Numerics;
using Xunit;

namespace Lumyte.UI.WebView.Tests;

/// <summary>Checks view requests against an explicitly fake host.</summary>
public sealed partial class ViewHostTests
{
    private sealed class FakeHost : IWebViewHost
    {
        internal List<UiInput> Inputs { get; } = [];

        internal Vector2 Size { get; private set; }

        internal Vector2? Point { get; private set; }

        internal UiInput? LastInput { get; private set; }

        internal bool Focused { get; private set; }

        internal bool Detached { get; private set; }

        public void ValidateSurface(UiSurface surface) => Assert.NotNull(surface);

        public void Viewport(Vector2 logicalSize, bool visible) => Size = logicalSize;

        public void Input(UiInput input, Vector2? localPosition)
        {
            Inputs.Add(input);
            LastInput = input;
            Point = localPosition;
        }

        public void Focus(bool focused) => Focused = focused;

        public void Detach() => Detached = true;
    }
}
