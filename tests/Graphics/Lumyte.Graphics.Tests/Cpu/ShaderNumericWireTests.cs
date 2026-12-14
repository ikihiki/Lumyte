using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Shared;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks explicit C# numeric wire layout authority without runtime codec repacking.</summary>
public sealed partial class ShaderNumericWireTests
{
    /// <summary>All supported numeric fields upload as one unchanged C# memory span.</summary>
    [Fact]
    public void ExplicitWireUploadsContiguouslyAndKeepsHistoricalSnapshots()
    {
        ShaderDataLayout layout = Layout();
        var value = new Wire(0x7fc12345u, -13, BitConverter.UInt32BitsToSingle(0xffc12345), new(1, 2), new(3, 4, 5), new(6, 7, 8, 9), Matrix4x4.CreateTranslation(10, 11, 12));
        Wire[] input = [value, value with { Unsigned = 0x80000000u }];
        _ = ShaderTransfer.ReflectFields(typeof(Wire));
        ShaderDataLayout.ValidateUnmanaged<Wire>(Artifact(ShaderTarget.Wgsl), ShaderTarget.Wgsl);
        ShaderValueSnapshot[] snapshots = input.Select(item => ShaderTransfer.Capture(in item)).ToArray();
        byte[] bytes = snapshots.SelectMany(snapshot => snapshot.Data.ToArray()).ToArray();
        Assert.All(snapshots, snapshot => layout.ValidateArguments(snapshot, true));
        Assert.Equal(MemoryMarshal.AsBytes(input.AsSpan()).ToArray(), bytes);
        Assert.Equal(224, bytes.Length);
        Assert.Equal(0x7fc12345u, BinaryPrimitives.ReadUInt32LittleEndian(snapshots[0].Data.Span));
        Assert.Equal(0x80000000u, BinaryPrimitives.ReadUInt32LittleEndian(snapshots[1].Data.Span));
        Assert.Equal(0xffc12345u, BinaryPrimitives.ReadUInt32LittleEndian(snapshots[0].Data.Span[8..]));
        Assert.Equal(7, snapshots[0].GetDiagnosticFields().Count);
        Assert.Empty(snapshots[0].Values);
        Array.Clear(bytes);
        input[0] = default;
        _ = ShaderTransfer.Capture(in input[0]);
        Assert.Equal(0x7fc12345u, BinaryPrimitives.ReadUInt32LittleEndian(snapshots[0].Data.Span));
        Assert.Empty(snapshots[0].Values);
    }

    /// <summary>Mismatched shader strides or offsets fail admission rather than rearranging C# fields.</summary>
    /// <param name="stride">The incompatible shader stride.</param>
    /// <param name="offset">The incompatible shader first-field offset.</param>
    [Theory]
    [InlineData(128, 0)]
    [InlineData(112, 4)]
    public void IncompatibleShaderFailsBeforeUpload(int stride, int offset)
    {
        IReadOnlyList<ShaderTransferField> fields = ShaderTransfer.ReflectFields(typeof(Wire));
        Assert.Throws<ArgumentException>(() => Layout(stride, offset).ValidateTransferLayout(112, fields, "Wire"));
        Wire value = default;
        ShaderValueSnapshot snapshot = ShaderTransfer.Capture(in value);
        Assert.Throws<ArgumentException>(() => Layout(stride, offset).ValidateArguments(snapshot, true));
        Assert.Equal(112, snapshot.Data.Length);
    }

    /// <summary>Opaque interface-bearing logical values cannot opt into numeric copying.</summary>
    [Fact]
    public void ManagedLogicalReferenceCannotBeBlitted() => Assert.Throws<ArgumentException>(() => ShaderTransfer.ReflectFields(typeof(ManagedWire)));

    /// <summary>A handwritten manifest cannot relocate the actual C# field or omit extra storage.</summary>
    [Fact]
    public void SpoofedNumericManifestIsRejectedAgainstActualStorage()
    {
        const string Reflection = """
            {"lumyteAbi":1,"parameters":[{"name":"__lumyte_schema_Spoof","type":{"kind":"resource","resultType":{"kind":"pointer","valueType":{"kind":"struct","name":"Spoof","sizes":[{"kind":"uniform","value":8,"alignment":4}],"fields":[{"name":"Value","type":{"kind":"scalar","scalarType":"uint32"},"binding":{"offset":0,"size":4}}]}}}}]}
            """;
        var artifact = ShaderArtifact.PackTarget(ShaderTarget.Wgsl, ShaderStage.Compute, "main", "test", [1], Reflection);
        var layout = ShaderDataLayout.Data(artifact, ShaderTarget.Wgsl, "Spoof");
        Assert.Throws<ArgumentException>(() => layout.ValidateTransferLayout(8, ShaderTransfer.ReflectFields(typeof(Spoof)), "Spoof"));
        Assert.Throws<ArgumentException>(() => layout.ValidateTransferLayout(8, ShaderTransfer.ReflectFields(typeof(OmittedStorage)), "Spoof"));
    }
}
