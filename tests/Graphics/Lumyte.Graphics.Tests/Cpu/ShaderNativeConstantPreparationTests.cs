using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks native root storage without a GPU or backend command writer.</summary>
public sealed partial class ShaderNativeConstantPreparationTests
{
    /// <summary>All target branches retain their distinct storage contracts.</summary>
    [Fact]
    public void PreparationSeparatesNativeStorageFromWgslUniform()
    {
        foreach (string prefix in new[] { string.Empty, "#include \"lumyte.slang\"\n" })
        {
            string prepared = ShaderSourcePreparation.Prepare(prefix + "struct Root { uint Value; }; ConstantBuffer<Root> arguments;");
            Assert.Contains("#elif defined(LUMYTE_SPIRV)", prepared);
            Assert.Contains("[[vk::push_constant]] ConstantBuffer<", prepared);
            Assert.Contains("register(b8, space0)", prepared);
            Assert.Contains("#else\n[[vk::binding(8, 0)]]", prepared);
        }
    }

    /// <summary>Storage is explicit and old uniform reflection is not upgraded to push constants.</summary>
    /// <param name="target">The compiled target.</param>
    /// <param name="binding">The reflected physical binding kind.</param>
    /// <param name="storage">The expected storage contract.</param>
    [Theory]
    [InlineData(ShaderTarget.SpirV, "pushConstantBuffer", "VkPushConstants")]
    [InlineData(ShaderTarget.SpirV, "descriptorTableSlot", "UniformBuffer")]
    [InlineData(ShaderTarget.Dxil, "constantBuffer", "D3DRoot32BitConstants")]
    [InlineData(ShaderTarget.Wgsl, "descriptorTableSlot", "UniformBuffer")]
    public void ReflectionRecordsStorage(ShaderTarget target, string binding, string storage)
    {
        string raw = "{\"parameters\":[{\"name\":\"arguments\",\"binding\":{\"kind\":\"" + binding + "\"}}]}";
        using var reflection = JsonDocument.Parse(ShaderSourcePreparation.CompleteReflection(raw, string.Empty, target));
        Assert.Equal(storage, reflection.RootElement.GetProperty("lumyteRootStorage").GetString());
        Assert.Equal(1, reflection.RootElement.GetProperty("lumyteAbi").GetInt32());
    }
}
