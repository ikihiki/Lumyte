using System.Buffers.Binary;
using System.Numerics;
using Lumyte.UI.Application.WebView.Cef;
using Xunit;

namespace Lumyte.UI.WebView.Tests;

/// <summary>Checks fixed native input bodies and primary-only routed ownership.</summary>
public sealed partial class InputCodecTests
{
    private static byte[] Encode(UiInput input, Vector2? position = null, float scale = 1)
    {
        Assert.True(CefInputCodec.TryEncode(input, position, scale, 123, out byte[][] packets));
        return Assert.Single(packets);
    }

    private static int I32(byte[] packet, int offset) => BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(offset));

    private sealed class RecordingHost : IWebViewHost
    {
        internal List<UiInput> Inputs { get; } = [];

        public void ValidateSurface(UiSurface surface)
        {
        }

        public void Viewport(Vector2 logicalSize, bool visible)
        {
        }

        public void Input(UiInput input, Vector2? localPosition) => Inputs.Add(input);

        public void Focus(bool focused)
        {
        }

        public void Detach()
        {
        }
    }
}
