using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Shared;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks consecutive raw capture and independent historical wire bytes.</summary>
public sealed partial class ShaderNumericCaptureTests
{
    /// <summary>Numeric ranges share the one exact-sized snapshot allocation.</summary>
    [Fact]
    public void NumericLeavesShareBoundedCpuChunks()
    {
        var value = new NumericArguments(12, 0x7fc12345);
        ShaderValueSnapshot snapshot = IShaderArguments.Capture(in value);
        Assert.True(MemoryMarshal.TryGetArray(snapshot.Data, out ArraySegment<byte> segment));
        Assert.Equal(400, segment.Array!.Length);
        Assert.Equal(400, snapshot.Data.Length);
        Assert.Empty(snapshot.Values);
        for (int i = 0; i < 12; i++)
        {
            Assert.Equal(unchecked(0x7fc12345 + i), BinaryPrimitives.ReadInt32LittleEndian(snapshot.Data.Span[(i * 4)..]));
        }

        Assert.All(snapshot.Data.ToArray().Skip(48), item => Assert.Equal((byte)0, item));
    }

    /// <summary>Repeated raw ranges and copies preserve every historical NaN payload.</summary>
    [Fact]
    public void DuplicateEmissionsKeepIndependentHistoricalBits()
    {
        var value = new NumericArguments(100, 0x7fc12345);
        ShaderValueSnapshot first = IShaderArguments.Capture(in value);
        ShaderValueSnapshot copy = first.Copy();
        value = new NumericArguments(100, unchecked((int)0x80000000));
        ShaderValueSnapshot later = IShaderArguments.Capture(in value);
        Assert.Equal(400, first.Data.Length);
        Assert.Empty(first.Values);
        Assert.Equal(first.Data.ToArray(), copy.Data.ToArray());
        Assert.True(MemoryMarshal.TryGetArray(first.Data, out ArraySegment<byte> original));
        Assert.True(MemoryMarshal.TryGetArray(copy.Data, out ArraySegment<byte> copied));
        Assert.NotSame(original.Array, copied.Array);
        for (int i = 0; i < 100; i++)
        {
            Assert.Equal(unchecked(0x7fc12345 + i), BinaryPrimitives.ReadInt32LittleEndian(first.Data.Span[(i * 4)..]));
            Assert.Equal(unchecked((int)0x80000000 + i), BinaryPrimitives.ReadInt32LittleEndian(later.Data.Span[(i * 4)..]));
        }
    }

    /// <summary>A handwritten codec runs once and shared helper aliases append in physical order.</summary>
    [Fact]
    public void HandwrittenCodecRunsOnceAndWriterAliasesAppendSafely()
    {
        var calls = new List<string>();
        var reference = new TestReference();
        var value = new AliasedArguments(calls, reference);
        ShaderValueSnapshot snapshot = IShaderArguments.Capture(in value);
        Assert.Equal(new[] { "write" }, calls);
        ShaderValue fixup = Assert.Single(snapshot.Values);
        Assert.Same(reference, fixup.Reference);
        Assert.Equal(typeof(IGraphicsTextureView), fixup.ValueType);
        Assert.Equal(8, fixup.Offset);
        Assert.All(snapshot.Data.ToArray().Skip(8).Take(16), item => Assert.Equal((byte)0, item));
        Assert.Equal(11, BinaryPrimitives.ReadInt32LittleEndian(snapshot.Data.Span));
        Assert.Equal(22, BinaryPrimitives.ReadInt32LittleEndian(snapshot.Data.Span[4..]));
        Assert.Equal(33, BinaryPrimitives.ReadInt32LittleEndian(snapshot.Data.Span[24..]));
        Assert.Equal(44, BinaryPrimitives.ReadInt32LittleEndian(snapshot.Data.Span[28..]));
        Assert.Equal(55, BinaryPrimitives.ReadInt32LittleEndian(snapshot.Data.Span[32..]));
        Assert.Equal(36, snapshot.Data.Length);
    }

    /// <summary>Raw long bytes remain transferable but incompatible uint shader fields fail diagnostics.</summary>
    [Fact]
    public void UnsupportedNumericTypeStillThrows()
    {
        UnsupportedArguments value = default;
        ShaderValueSnapshot snapshot = IShaderArguments.Capture(in value);
        Assert.Equal(1L, BinaryPrimitives.ReadInt64LittleEndian(snapshot.Data.Span));
        Assert.Empty(snapshot.Values);
        const string Reflection = """
            {"parameters":[{"name":"arguments","type":{"kind":"constantBuffer","elementType":{"kind":"struct","name":"UnsupportedArguments","sizes":[{"kind":"uniform","value":8,"alignment":4}],"fields":[{"name":"Unsupported","type":{"kind":"scalar","scalarType":"uint32"},"binding":{"offset":0,"size":4}}]}}}]}
            """;
        var target = new ShaderTargetData(ShaderTarget.Wgsl, ShaderStage.Compute, "main", "test", "row-major", [32], Reflection);
        Assert.Throws<ArgumentException>(() => ShaderDataLayout.Root(target, "arguments").ValidateArguments(snapshot, true));
    }
}
