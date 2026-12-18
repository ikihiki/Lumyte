using System.Text.Json;
using Xunit;

namespace Lumyte.Graphics.Direct3D12.Tests;

/// <summary>Category-specific test cases.</summary>
public sealed partial class PackedMeshSignatureTests
{
    /// <summary>The combined highest allocated vertex and primitive rows enforce the exact boundary.</summary>
    [Fact]
    public void CombinedPackedRowsHaveExactBoundary()
    {
        using var metadata = JsonDocument.Parse("""
            { "maxOutputVertices": 3, "maxOutputPrimitives": 1, "payloadBytes": 0, "outputs": [] }
            """);
        byte[] code = Container(30, 0);
        Assert.Equal(32UL, Direct3D12MeshPipeline.ReadOutputSignatureRows(code));
        Direct3D12MeshPipeline.ValidateNativeOutput(metadata.RootElement, code);
        code = Container(31, 0);
        Assert.Equal(33UL, Direct3D12MeshPipeline.ReadOutputSignatureRows(code));
        Assert.Throws<NotSupportedException>(() => Direct3D12MeshPipeline.ValidateNativeOutput(metadata.RootElement, code));
    }

    /// <summary>Truncated, absent, duplicate and corrupt signature tables fail closed.</summary>
    [Fact]
    public void MalformedSignaturesAreRejected()
    {
        byte[] code = Container(0, 0);
        Assert.Throws<ArgumentException>(() => Direct3D12MeshPipeline.ReadOutputSignatureRows(code.AsSpan(0, code.Length - 1)));
        Write(code, 32, uint.MaxValue);
        Assert.Throws<ArgumentException>(() => Direct3D12MeshPipeline.ReadOutputSignatureRows(code));
        code = Container(0, 0);
        Write(code, 52, uint.MaxValue);
        Assert.Throws<ArgumentException>(() => Direct3D12MeshPipeline.ReadOutputSignatureRows(code));
        code = Container(0, 0);
        "OSG1"u8.CopyTo(code.AsSpan(88));
        Assert.Throws<ArgumentException>(() => Direct3D12MeshPipeline.ReadOutputSignatureRows(code));
        code = Container(0, 0);
        "ISG1"u8.CopyTo(code.AsSpan(40));
        Assert.Throws<ArgumentException>(() => Direct3D12MeshPipeline.ReadOutputSignatureRows(code));
        code = Container(0, 0);
        Write(code, 56, uint.MaxValue);
        Assert.Throws<ArgumentException>(() => Direct3D12MeshPipeline.ReadOutputSignatureRows(code));
        code = Container(0, 0);
        Write(code, 44, uint.MaxValue);
        Assert.Throws<ArgumentException>(() => Direct3D12MeshPipeline.ReadOutputSignatureRows(code));
        code = Container(0, 0);
        code[80] = 0x10;
        Assert.Throws<ArgumentException>(() => Direct3D12MeshPipeline.ReadOutputSignatureRows(code));
    }

    /// <summary>Native output and payload budgets remain independent of packed signature size.</summary>
    /// <param name="vertices">The declared vertex array size.</param>
    /// <param name="payload">The payload bytes.</param>
    /// <param name="valid">Whether the rounded storage fits.</param>
    [Theory]
    [InlineData(256, 0, true)]
    [InlineData(256, 15360, true)]
    [InlineData(256, 15361, false)]
    [InlineData(257, 0, false)]
    [InlineData(1, 48129, false)]
    public void OutputStorageBudgetsRemainChecked(int vertices, int payload, bool valid)
    {
        object[] outputs = Enumerable.Range(0, 8).Select(_ => (object)new { type = "float4", perPrimitive = false }).ToArray();
        using var metadata = JsonDocument.Parse(JsonSerializer.Serialize(new { maxOutputVertices = vertices, maxOutputPrimitives = 1, payloadBytes = payload, outputs }));
        byte[] code = Container(0, 0);
        if (valid)
        {
            Direct3D12MeshPipeline.ValidateNativeOutput(metadata.RootElement, code);
        }
        else
        {
            Assert.Throws<NotSupportedException>(() => Direct3D12MeshPipeline.ValidateNativeOutput(metadata.RootElement, code));
        }
    }
}
