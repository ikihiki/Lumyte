using System.Buffers.Binary;
using System.Text;

namespace Lumyte.UI.WebView.Tests;

/// <summary>Engine-free bounded scripting and origin security contracts.</summary>
public sealed partial class ScriptBridgeTests
{
    private static byte[] Reply(byte[] request, long? epoch = null, uint status = 0, string json = "42")
    {
        byte[] body = new byte[20 + Encoding.UTF8.GetByteCount(json)];
        request.AsSpan(0, 16).CopyTo(body);
        if (epoch is { } value)
        {
            BinaryPrimitives.WriteInt64LittleEndian(body.AsSpan(8), value);
        }

        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(16), status);
        Encoding.UTF8.GetBytes(json).CopyTo(body, 20);
        return body;
    }
}
