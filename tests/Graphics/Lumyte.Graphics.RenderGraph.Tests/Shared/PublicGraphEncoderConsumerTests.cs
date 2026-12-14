using System.Buffers.Binary;
using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Exercises graph-native inputs from an assembly with no friend access to graphics internals.</summary>
public sealed partial class PublicGraphEncoderConsumerTests
{
    private static GraphicsPipelineRenderPassDesc Attachments(GraphicsPipelineTexture target) => new()
    {
        ColorAttachments = [new() { Texture = target, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store }],
    };

    private static ShaderArtifact Artifact(ShaderStage stage, bool hasRoot = true)
    {
        // Metadata-only fixture: public artifact packing validates the header; no shader compiler or GPU is used.
        object Scalar(string name) => new { kind = "scalar", scalarType = name };
        object Vector(int count) => new { kind = "vector", elementType = Scalar("float32"), elementCount = count };
        object Field(string name, object type, int offset, int size) => new { name, type, binding = new { kind = "uniform", offset, size } };
        object[] fields = [Field("Float", Scalar("float32"), 0, 4), Field("Int", Scalar("int32"), 4, 4), Field("UInt", Scalar("uint32"), 8, 4), Field("Vector2", Vector(2), 16, 8), Field("Vector3", Vector(3), 32, 12), Field("Vector4", Vector(4), 48, 16), Field("Matrix", new { kind = "matrix", rowCount = 4, columnCount = 4, elementType = Scalar("float32") }, 64, 64)];
        string reflection = JsonSerializer.Serialize(new
        {
            parameters = new[] { new { name = "arguments", type = new { kind = "constantBuffer", elementType = new { kind = "struct", name = "ConsumerInputs", fields, sizes = new[] { new { kind = "uniform", value = 128, alignment = 16 } } } } } },
        });
        byte[] code = new byte[20];
        BinaryPrimitives.WriteUInt32LittleEndian(code, 0x07230203);
        return ShaderArtifact.PackTarget(ShaderTarget.SpirV, stage, "main", "metadata-only-test-fixture", code, hasRoot ? reflection : "{\"parameters\":[]}");
    }
}
