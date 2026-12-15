using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Shared;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks explicit C# numeric wire layout authority without runtime codec repacking.</summary>
public sealed partial class ShaderNumericWireTests
{
    private static async Task<Wire[]> ReadUploadAsync(IGraphicDevice device, IGraphicsBuffer<Wire> upload)
    {
        upload.Unmap();
        using IGraphicsBuffer<Wire> readback = device.CreateBuffer<Wire>(new() { Count = 2, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        commands.Barrier(new BufferBarrierDesc<Wire> { Buffer = upload.SliceElements(0, 2), Before = new(PipelineStage.Host, ResourceAccess.HostWrite), After = new(PipelineStage.Copy, ResourceAccess.CopyRead) });
        commands.CopyBuffer(upload.SliceElements(0, 2), readback.SliceElements(0, 2));
        commands.Barrier(new BufferBarrierDesc<Wire> { Buffer = readback.SliceElements(0, 2), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.Host, ResourceAccess.HostRead) });
        commands.Finish();
        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
        try
        {
            await submission.WaitAsync();
        }
        catch
        {
            await device.WaitForRetirementAsync();
            throw;
        }

        await readback.MapAsync();
        var result = new Wire[2];
        readback.CopyTo(result);
        readback.Unmap();
        await upload.MapAsync();
        return result;
    }

    private static ShaderDataLayout Layout(int stride = 112, int firstOffset = 0)
        => ShaderDataLayout.Data(Artifact(ShaderTarget.Wgsl, stride, firstOffset), ShaderTarget.Wgsl, "Wire");

    private static ShaderArtifact Artifact(ShaderTarget target, int stride = 112, int firstOffset = 0)
    {
        object Scalar(string scalar) => new { kind = "scalar", scalarType = scalar };
        object Vector(int count) => new { kind = "vector", elementType = new { scalarType = "float32" }, elementCount = count };
        object Field(string name, object type, int offset, int size) => new { name, type, binding = new { offset, size } };
        var type = new
        {
            kind = "struct",
            name = "Wire",
            sizes = new[] { new { kind = "uniform", value = stride, alignment = 4 } },
            fields = new[]
            {
                Field("Unsigned", Scalar("uint32"), firstOffset, 4),
                Field("Signed", Scalar("int32"), 4, 4),
                Field("Scalar", Scalar("float32"), 8, 4),
                Field("Pair", Vector(2), 12, 8),
                Field("Triple", Vector(3), 20, 12),
                Field("Quad", Vector(4), 32, 16),
                Field("Matrix", new { kind = "matrix", rowCount = 4, columnCount = 4, elementType = new { scalarType = "float32" } }, 48, 64),
            },
        };
        string json = JsonSerializer.Serialize(new
        {
            lumyteAbi = 1,
            parameters = new[] { new { name = "__lumyte_schema_Wire", type = new { kind = "resource", resultType = new { kind = "pointer", valueType = type } } } },
        });
        byte[] code = target == ShaderTarget.SpirV ? new byte[20] : [1];
        if (target == ShaderTarget.SpirV)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(code, 0x07230203);
        }

        return ShaderArtifact.PackTarget(target, ShaderStage.Compute, "main", "test", code, json);
    }

    [StructLayout(LayoutKind.Explicit, Size = 112)]
    private readonly record struct Wire(
        [field: FieldOffset(0)] uint Unsigned,
        [field: FieldOffset(4)] int Signed,
        [field: FieldOffset(8)] float Scalar,
        [field: FieldOffset(12)] Vector2 Pair,
        [field: FieldOffset(20)] Vector3 Triple,
        [field: FieldOffset(32)] Vector4 Quad,
        [field: FieldOffset(48)] Matrix4x4 Matrix);

    private readonly record struct ManagedWire(IGpuRef<IGraphicsTextureView>? Texture);

    [StructLayout(LayoutKind.Explicit, Size = 8)]
    private readonly record struct Spoof([field: FieldOffset(4)] uint Value);

    [StructLayout(LayoutKind.Explicit, Size = 8)]
    private readonly record struct OmittedStorage(
        [field: FieldOffset(0)] uint Value,
        [field: FieldOffset(0)] uint Overlap);
}
