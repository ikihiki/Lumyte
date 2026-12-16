using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Samples;
using Lumyte.Graphics.Shaders;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Category-specific test cases.</summary>
public sealed partial class ShaderTests
{
    /// <summary>Checks embedded and freshly compiled WGSL modules on every contract backend.</summary>
    /// <returns>The completion of the shader checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractLoadsAndCompilesShadersAsync()
    {
        using IDisposable deviceOwner = GpuContractDevice.Create(out IGraphicDevice device);
        Assert.Contains("Shader checks passed", ShaderExercise.Run(device));
        Assert.Contains("Online shader checks passed", await ShaderExercise.RunOnlineAsync(device, new SlangShaderCompiler()));
    }
}
