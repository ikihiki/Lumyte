using System.Buffers.Binary;
using Xunit;

namespace Lumyte.Graphics.Direct3D12.Tests;

/// <summary>Checks native signature admission using compiled DXIL without a Windows driver.</summary>
[Trait("Execution", "Integration")]
public sealed partial class PackedMeshSignatureTests
{
    private static byte[] Container(uint vertexRegister, uint primitiveRegister)
    {
        // Minimal serialized OSG1/PSG1 fixtures isolate allocation and bounds validation.
        byte[] code = new byte[136];
        "DXBC"u8.CopyTo(code);
        Write(code, 20, 1);
        Write(code, 24, (uint)code.Length);
        Write(code, 28, 2);
        Write(code, 32, 40);
        Write(code, 36, 88);
        for (int i = 0; i < 2; i++)
        {
            int part = 40 + (i * 48);
            (i == 0 ? "OSG1"u8 : "PSG1"u8).CopyTo(code.AsSpan(part));
            Write(code, part + 4, 40);
            Write(code, part + 8, 1);
            Write(code, part + 12, 8);
            Write(code, part + 36, i == 0 ? vertexRegister : primitiveRegister);
            code[part + 40] = 1;
        }

        return code;
    }

    private static void Write(byte[] bytes, int offset, uint value)
        => BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset, 4), value);
}
