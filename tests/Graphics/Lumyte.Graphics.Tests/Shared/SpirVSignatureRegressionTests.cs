using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Shaders;
using Lumyte.Graphics.Vulkan;
using Silk.NET.Vulkan;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Real SPIR-V arrays and matrices retain every native occupied location.</summary>
[Trait("Execution", "Integration")]
public sealed partial class SpirVSignatureRegressionTests
{
    private const string Mesh = """
        struct Vertex { float4 position : SV_Position; [[vk::location(3)]] nointerpolation float4 colors[2] : COLOR0; };
        [shader("mesh")] [numthreads(1,1,1)] [outputtopology("triangle")]
        void main(out vertices Vertex vertices[3], out indices uint3 triangles[1])
        {
            SetMeshOutputCounts(3,1);
            for(uint i=0;i<3;i++) { vertices[i].position=float4(0,0,0,1); vertices[i].colors[0]=float4(1,0,0,1); vertices[i].colors[1]=float4(0,1,0,1); }
            triangles[0]=uint3(0,1,2);
        }
        """;

    private static async Task<ShaderTargetData> CompileAsync(string source, ShaderStage stage) =>
        (await new SlangShaderCompiler().CompileAsync(new() { Source = source, Stage = stage, Target = ShaderTarget.SpirV })).GetTarget(ShaderTarget.SpirV);

    private static JsonElement[] Inputs(ShaderTargetData data)
    {
        using var doc = JsonDocument.Parse(data.ReflectionJson);
        return doc.RootElement.GetProperty("lumyteFragmentInputs").EnumerateArray().Select(v => v.Clone()).ToArray();
    }

    private static void AssertSignature(JsonElement[] values, uint location, int count, string type, string interpolation)
    {
        Assert.Equal(Enumerable.Range(0, count).Select(i => location + (uint)i), values.Select(v => v.GetProperty("location").GetUInt32()));
        Assert.All(values, v =>
        {
            Assert.Equal(type, v.GetProperty("type").GetString());
            Assert.Equal(interpolation, v.GetProperty("interpolation").GetString());
            Assert.False(v.GetProperty("perPrimitive").GetBoolean());
        });
    }

    private static void ValidateVulkan(ShaderTargetData mesh, uint bytes, uint components)
    {
        var device = (VulkanDevice)RuntimeHelpers.GetUninitializedObject(typeof(VulkanDevice));

        // Only managed capability validation is invoked; no device methods or native handles are used.
        typeof(VulkanDevice).GetField("<Caps>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(device, new DeviceCaps
        {
            ShaderTarget = ShaderTarget.SpirV,
            Features = GraphicsFeatures.MeshShader,
            MeshShaderLimits = new() { Workgroup = new() { MaxSizeX = 1, MaxSizeY = 1, MaxSizeZ = 1, MaxInvocations = 1 }, MaxOutputVertices = 3, MaxOutputPrimitives = 1, MaxOutputMemoryBytes = 1024, MaxPayloadAndOutputMemoryBytes = 1024 },
        });
        typeof(VulkanDevice).GetProperty("MeshProperties", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(device, new PhysicalDeviceMeshShaderPropertiesEXT
        {
            MeshOutputPerVertexGranularity = 4,
            MeshOutputPerPrimitiveGranularity = 1,
            MaxMeshOutputComponents = components,
            MaxMeshOutputMemorySize = bytes,
            MaxMeshPayloadAndOutputMemorySize = bytes,
        });
        Type validation = typeof(VulkanDevice).Assembly.GetType("Lumyte.Graphics.Vulkan.VulkanMeshValidation", true)!;
        validation.GetMethod("Program", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [device, new MeshPipelineDesc { MeshShader = null! }, mesh, null, null]);
        GC.SuppressFinalize(device);
    }
}
