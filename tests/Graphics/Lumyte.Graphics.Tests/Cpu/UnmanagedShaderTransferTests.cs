using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Exercises ordinary nonpartial unmanaged values without a transfer interface.</summary>
public sealed partial class UnmanagedShaderTransferTests
{
    /// <summary>Padding, explicit offsets and element stride remain the actual managed representation.</summary>
    [Fact]
    public void OrdinaryStructRetainsPaddingAndStride()
    {
        var values = new PaddedValue[2];
        Span<byte> bytes = MemoryMarshal.AsBytes(values.AsSpan());
        bytes.Fill(0xA5);
        values[0].Header = 7;
        values[0].Position = new(11, 12, 13);
        values[0].Tail = 19;
        values[1].Header = 23;
        byte[] expected = bytes[..32].ToArray();
        ShaderValueSnapshot snapshot = ShaderTransfer.Capture(in values[0]);
        bytes.Clear();

        Assert.False(typeof(IShaderArguments).IsAssignableFrom(typeof(PaddedValue)));
        Assert.Equal(32, Unsafe.SizeOf<PaddedValue>());
        Assert.Equal(64, bytes.Length);
        Assert.Equal(expected, snapshot.Data.ToArray());
        Assert.Equal(0xA5, snapshot.Data.Span[4]);
        Assert.Equal(0xA5, snapshot.Data.Span[31]);
        Assert.Empty(snapshot.Values);
        var layout = new BufferLayout<PaddedValue>(32, 32, 4, 4);
        Assert.Equal(64UL, layout.GetSizeInBytes(2));
        Assert.Empty(snapshot.Fields);
        Assert.Null(snapshot.DiagnosticFields);
        Assert.Equal(typeof(PaddedValue), snapshot.DiagnosticType);
        IReadOnlyList<ShaderTransferField> fields = ShaderTransfer.ReflectFields(typeof(PaddedValue));
        Assert.Same(fields, snapshot.GetDiagnosticFields());
        Assert.Contains(fields, field => field.Path == "Position" && field.Offset == 8 && field.Size == 12);
        Assert.Same(ShaderTransfer.Fields<PaddedValue>(), fields);
        Assert.Same(ShaderTransfer.Fields(typeof(PaddedValue)), fields);
    }

    /// <summary>External System.Numerics types need neither registration nor generated implementations.</summary>
    [Fact]
    public void ExternalNumericValuesAreCopiedWithoutConversion()
    {
        var value = Matrix4x4.CreateTranslation(11, 12, 13);
        ShaderValueSnapshot snapshot = ShaderTransfer.Capture(in value, "camera", "CameraMatrix");
        Assert.Equal("camera", snapshot.RootParameter);
        Assert.Equal("CameraMatrix", snapshot.ShaderTypeName);
        Assert.Equal(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in value, 1)).ToArray(), snapshot.Data.ToArray());
        Assert.Equal("float3", ShaderTransfer.TypeName<Vector3>());
        Assert.Equal("float4x4", ShaderTransfer.TypeName<Matrix4x4>());
    }

    /// <summary>Normal SetArguments overload resolution selects the constrained raw path.</summary>
    [Fact]
    public void ComputeEncoderAcceptsOrdinaryStructAndCapturesImmediately()
    {
        var target = new CaptureEncoder();
        IComputeEncoder encoder = target;
        var value = new PaddedValue { Header = 17 };
        encoder.SetArguments(in value);
        value.Header = 29;
        Assert.Equal(17u, MemoryMarshal.Read<uint>(target.Storage!.Bytes));
        Assert.Equal("PaddedValue", target.Root!.ShaderTypeName);
        encoder.SetArguments(in value, rootParameter: "scene", shaderTypeName: "Scene");
        Assert.Equal("scene", target.Root!.RootParameter);
        Assert.Equal("Scene", target.Root!.ShaderTypeName);
    }
}
