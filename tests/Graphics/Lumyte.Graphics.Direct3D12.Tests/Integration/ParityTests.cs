using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Samples;
using Lumyte.Graphics.Shaders;
using Lumyte.Graphics.Shared;
using Xunit;

namespace Lumyte.Graphics.Direct3D12.Tests;

/// <summary>Category-specific test cases.</summary>
public sealed partial class ParityTests
{
    /// <summary>Checks DXIL helper reflection and root binding without GPU execution.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Fact]
    public async Task OnlineHelperCompilesAsync()
    {
        using Stream source = typeof(ShaderBindingExercise).Assembly.GetManifestResourceStream("Lumyte.Shaders.binding-compute.slang")!;
        using var reader = new StreamReader(source);
        ShaderArtifact artifact = await new SlangShaderCompiler().CompileAsync(new() { Source = await reader.ReadToEndAsync(), Target = ShaderTarget.Dxil });
        ShaderTargetData target = artifact.GetTarget(ShaderTarget.Dxil);
        Assert.Contains("lumyteAbi", target.ReflectionJson);
        Assert.Contains("BindingNode", target.ReflectionJson);
        Assert.NotEmpty(target.Code.ToArray());
        ShaderTargetData offline = ShaderArtifact.LoadEmbedded(typeof(ShaderBindingExercise).Assembly, "Lumyte.Shaders.binding-compute.lshader").GetTarget(ShaderTarget.Dxil);
        Assert.True(ShaderDataLayout.Root(target, "arguments").Matches(ShaderDataLayout.Root(offline, "arguments")));
        Assert.True(ShaderDataLayout.Data(target, "BindingNode").Matches(ShaderDataLayout.Data(offline, "BindingNode")));
    }
}
