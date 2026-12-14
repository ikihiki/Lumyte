using System.Buffers.Binary;
using System.Text.Json;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Exercises standard pass declarations and ordinary argument codecs without friend access.</summary>
public sealed partial class PublicGraphEncoderConsumerTests
{
    private static ShaderArtifact LinkArtifact(bool element)
    {
        object Reference(string name, string kind, int offset) => new { name, type = new { kind = "struct", name = kind }, binding = new { kind = "uniform", offset, size = 16 } };
        object[] fields = element ? [Reference("Texture", "GpuTextureRef", 0)] :
        [
            Reference("Data", "GpuBufferRef", 0),
            new { name = "Float", type = new { kind = "scalar", scalarType = "float32" }, binding = new { kind = "uniform", offset = 16, size = 4 } },
        ];
        string reflection = JsonSerializer.Serialize(new
        {
            parameters = new[] { new { name = "arguments", type = new { kind = "constantBuffer", elementType = new { kind = "struct", name = element ? "ConsumerLink" : "ConsumerLinkRoot", fields, sizes = new[] { new { kind = "uniform", value = element ? 16 : 32, alignment = 16 } } } } } },
            lumyteReferenceTargets = new Dictionary<string, string> { ["ConsumerLinkRoot.Data"] = "ConsumerLink" },
        });
        byte[] code = new byte[20];
        BinaryPrimitives.WriteUInt32LittleEndian(code, 0x07230203);
        return ShaderArtifact.PackTarget(ShaderTarget.SpirV, ShaderStage.Compute, "main", "metadata-only-test-fixture", code, reflection);
    }

    private static ShaderArtifact TextureArtifact(ShaderStage stage)
    {
        object Field(string name, string kind, int offset, int size) => new { name, type = new { kind = "struct", name = kind }, binding = new { kind = "uniform", offset, size } };
        object[] fields =
        [
            Field("Input", "GpuTextureRef", 0, 16),
            Field("Backdrop", "GpuTextureRef", 16, 16),
            new { name = "Float", type = new { kind = "scalar", scalarType = "float32" }, binding = new { kind = "uniform", offset = 32, size = 4 } },
        ];
        string reflection = JsonSerializer.Serialize(new
        {
            parameters = new[] { new { name = "arguments", type = new { kind = "constantBuffer", elementType = new { kind = "struct", name = "ConsumerTextureInputs", fields, sizes = new[] { new { kind = "uniform", value = 48, alignment = 16 } } } } } },
        });
        byte[] code = new byte[20];
        BinaryPrimitives.WriteUInt32LittleEndian(code, 0x07230203);
        return ShaderArtifact.PackTarget(ShaderTarget.SpirV, stage, "main", "metadata-only-test-fixture", code, reflection);
    }
}
