using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Shared;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks C#-authoritative bulk captures and handwritten codecs.</summary>
public sealed partial class ShaderBulkCaptureTests
{
    private static ShaderDataLayout ReferenceLayout()
    {
        string reflection = """
            {"lumyteAbi":1,"parameters":[{"name":"__lumyte_schema_RefDatum","type":{"kind":"resource","resultType":{"kind":"pointer","valueType":{"kind":"struct","name":"RefDatum","sizes":[{"kind":"uniform","value":32,"alignment":16}],"fields":[{"name":"Value","type":{"kind":"scalar","scalarType":"uint32"},"binding":{"offset":0,"size":4}},{"name":"Texture","type":{"kind":"struct","name":"GpuTextureRef"},"binding":{"offset":16,"size":16}}]}}}}]}
            """;
        return ShaderDataLayout.Data(ShaderArtifact.PackTarget(ShaderTarget.Wgsl, ShaderStage.Compute, "main", "test", [1], reflection).GetTarget(ShaderTarget.Wgsl), "RefDatum");
    }

    private static ShaderDataLayout Layout(int firstOffset = 0, int secondOffset = 8)
    {
        var type = new
        {
            kind = "struct",
            name = "Datum",
            sizes = new[] { new { kind = "uniform", value = 16, alignment = 4 } },
            fields = new[]
            {
                new { name = "First", type = new { kind = "scalar", scalarType = "uint32" }, binding = new { offset = firstOffset, size = 4 } },
                new { name = "Second", type = new { kind = "scalar", scalarType = "uint32" }, binding = new { offset = secondOffset, size = 4 } },
            },
        };
        string reflection = JsonSerializer.Serialize(new
        {
            lumyteAbi = 1,
            parameters = new[] { new { name = "__lumyte_schema_Datum", type = new { kind = "resource", resultType = new { kind = "pointer", valueType = type } } } },
        });
        return ShaderDataLayout.Data(ShaderArtifact.PackTarget(ShaderTarget.Wgsl, ShaderStage.Compute, "main", "test", [1], reflection).GetTarget(ShaderTarget.Wgsl), "Datum");
    }

    private static byte[] CaptureBatch<T>(T[] input, out ShaderValueSnapshot[] snapshots)
        where T : struct, IShaderArguments
    {
        snapshots = input.Select(item => IShaderArguments.Capture(in item)).ToArray();
        return snapshots.SelectMany(snapshot => snapshot.Data.ToArray()).ToArray();
    }

    private readonly record struct RefDatum(uint Value, List<string> Events) : IShaderArguments
    {
        public static string ShaderTypeName => "RefDatum";

        public static int TransferSize => 32;

        public static int ReferenceCount => 1;

        public static IReadOnlyList<ShaderTransferField> TransferFields =>
            [new(nameof(Value), 0, 4, typeof(uint)), new("Texture", 16, 16, typeof(ShaderReferenceSlot), true)];

        public void Write<TWriter>(ref TWriter writer)
            where TWriter : IShaderValueWriter, allows ref struct
        {
            Events.Add("write");
            uint value = Value;
            writer.WriteValue(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in value, 1)));
            writer.WriteValue(new byte[12]);
            writer.WriteReference<IGraphicsTextureView>(null);
        }
    }

    private readonly record struct Datum(uint First, uint Second, int Mode, List<int> Calls) : IShaderArguments
    {
        public static string ShaderTypeName => "Datum";

        public static int TransferSize => 16;

        public static int ReferenceCount => 0;

        public static IReadOnlyList<ShaderTransferField> TransferFields =>
            [new(nameof(First), 0, 4, typeof(uint)), new(nameof(Second), 8, 4, typeof(uint))];

        public void Write<TWriter>(ref TWriter writer)
            where TWriter : IShaderValueWriter, allows ref struct
        {
            Calls.Add(Mode);
            if (Mode == 5)
            {
                throw new InvalidOperationException("codec failure");
            }

            byte[] bytes = new byte[16];

            // Application construction order does not change the authoritative physical wire order.
            if (Mode == 1)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), Second);
                BinaryPrimitives.WriteUInt32LittleEndian(bytes, First);
            }
            else
            {
                BinaryPrimitives.WriteUInt32LittleEndian(bytes, First);
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), Second);
            }

            writer.WriteValue(Mode == 2 ? bytes.AsSpan(0, 4) : bytes);
        }
    }
}
