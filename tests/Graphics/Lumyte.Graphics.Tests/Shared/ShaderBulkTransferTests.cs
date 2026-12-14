using System.Runtime.InteropServices;
using System.Text.Json;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks byte-authoritative packing and optional reflection diagnostics.</summary>
public sealed partial class ShaderBulkTransferTests
{
    private static ShaderTransferField[] Fields() => [new("First", 0, 4, typeof(uint)), new("Last", 4, 4, typeof(uint))];

    private static ShaderTargetData Target(bool reference = false)
    {
        object scalar = new { kind = "scalar", scalarType = "uint32" };
        object[] fields = reference
            ? [new { name = "First", type = scalar, binding = new { offset = 0, size = 4 } },
               new { name = "Resource", type = (object)new { kind = "struct", name = "GpuTextureRef" }, binding = new { offset = 4, size = 16 } },
               new { name = "Last", type = scalar, binding = new { offset = 20, size = 4 } }]
            : [new { name = "First", type = scalar, binding = new { offset = 0, size = 4 } },
               new { name = "Last", type = scalar, binding = new { offset = 4, size = 4 } }];
        string json = JsonSerializer.Serialize(new
        {
            parameters = new[]
            {
                new
                {
                    name = "arguments",
                    type = new
                    {
                        kind = "constantBuffer",
                        elementType = new
                        {
                            kind = "struct",
                            name = "Wire",
                            sizes = new[] { new { kind = "uniform", value = reference ? 24 : 8, alignment = 4 } },
                            fields,
                        },
                    },
                },
            },
        });
        return new(ShaderTarget.Wgsl, ShaderStage.Compute, "main", "test", "row-major", [32], json);
    }

    [StructLayout(LayoutKind.Explicit, Size = 8)]
    private struct OrdinaryWire
    {
        [FieldOffset(4)]
        public uint First;

        [FieldOffset(0)]
        public uint Last;
    }

    private struct PaddedUnconstructibleData : IShaderArguments
    {
        public PaddedUnconstructibleData()
        {
            throw new InvalidOperationException("Static sizing must not construct values.");
        }

        public static string ShaderTypeName => "Wire";

        public static int TransferSize => 12;

        public static int ReferenceCount => 0;

        public static IReadOnlyList<ShaderTransferField> TransferFields => Fields();

        public void Write<TWriter>(ref TWriter writer)
            where TWriter : IShaderValueWriter, allows ref struct => throw new InvalidOperationException("Static sizing must not capture values.");
    }

    private struct UnconstructibleData : IShaderArguments
    {
        public UnconstructibleData()
        {
            throw new InvalidOperationException("Must not construct shader values to determine stride.");
        }

        public static string ShaderTypeName => "Wire";

        public static int TransferSize => 8;

        public static int ReferenceCount => 0;

        public static IReadOnlyList<ShaderTransferField> TransferFields => Fields();

        public void Write<TWriter>(ref TWriter writer)
            where TWriter : IShaderValueWriter, allows ref struct => throw new InvalidOperationException("Must not serialize shader values to determine stride.");
    }
}
