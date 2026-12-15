using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks deterministic mesh declarations, dispatch limits and stage compatibility.</summary>
public sealed partial class MeshContractTests
{
    private static DeviceCaps Caps() => new()
    {
        ShaderTarget = ShaderTarget.Dxil,
        Features = GraphicsFeatures.MeshShader,
        MeshShaderLimits = new()
        {
            Workgroup = new() { MaxSizeX = 128, MaxSizeY = 128, MaxSizeZ = 128, MaxInvocations = 128 },
            MaxOutputVertices = 3,
            MaxOutputPrimitives = 1,
            MaxSharedMemoryBytes = 1024,
            MaxPayloadBytes = 1024,
            MaxPayloadAndSharedMemoryBytes = 1024,
            MaxOutputMemoryBytes = 48,
            MaxPayloadAndOutputMemoryBytes = 1024,
        },
    };

    private static ShaderTargetData Data()
    {
        const string Reflection = "{\"parameters\":[],\"entryPoints\":[{\"name\":\"main\",\"stage\":\"mesh\"}],\"lumyteMesh\":{\"version\":1,\"stage\":\"mesh\",\"entryPoint\":\"main\",\"requiredFeatures\":8,\"workgroupSize\":[1,1,1],\"sharedMemoryBytes\":0,\"payloadBytes\":0,\"payloadAbi\":\"\",\"outputTopology\":\"triangle\",\"maxOutputVertices\":3,\"maxOutputPrimitives\":1,\"outputMemoryBytes\":48,\"outputs\":[]}}";
        return new(ShaderTarget.Dxil, ShaderStage.Mesh, "main", "test", "row-major", [], Reflection);
    }
}
