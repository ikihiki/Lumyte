using System.Reflection;
using System.Text.Json;
using Lumyte.Graphics.Shaders;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Category-specific test cases.</summary>
public sealed partial class SpirVSignatureRegressionTests
{
    /// <summary>OpTypeMatrix expands native columns even on compilers that use struct wrappers.</summary>
    [Fact]
    public void NativeMatrixOpcodeExpandsColumns()
    {
        uint[] words =
        [
            0x07230203, 0x00010500, 0, 8, 0,
            (3u << 16) | 22, 1, 32,
            (4u << 16) | 23, 2, 1, 3,
            (4u << 16) | 24, 3, 2, 2,
            (4u << 16) | 32, 4, 1, 3,
            (4u << 16) | 71, 5, 30, 6,
            (4u << 16) | 59, 4, 5, 1,
        ];
        byte[] code = words.SelectMany(BitConverter.GetBytes).ToArray();
        Type reflection = typeof(SlangShaderCompiler).Assembly.GetType("Lumyte.Graphics.Shaders.MeshSpirVReflection", true)!;
        var inputs = (System.Text.Json.Nodes.JsonArray)reflection.GetMethod("Inputs", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [code])!;
        using var doc = JsonDocument.Parse(inputs.ToJsonString());
        AssertSignature(doc.RootElement.EnumerateArray().ToArray(), 6, 2, "float3", "linear");
        uint[] decorated = [.. words, (3u << 16) | 71, 5, 5271, (3u << 16) | 71, 5, 14];
        byte[] primitiveCode = decorated.SelectMany(BitConverter.GetBytes).ToArray();
        var primitive = (System.Text.Json.Nodes.JsonArray)reflection.GetMethod("Inputs", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [primitiveCode])!;
        Assert.All(primitive, value =>
        {
            Assert.True(value!["perPrimitive"]!.GetValue<bool>());
            Assert.Equal("nointerpolation", value["interpolation"]!.GetValue<string>());
        });
    }
}
