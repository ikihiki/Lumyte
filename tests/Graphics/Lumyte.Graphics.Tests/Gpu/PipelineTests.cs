using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Samples;
using Lumyte.Graphics.Shaders;
using Lumyte.Graphics.Vulkan;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Validates GPU pipelines through common sample APIs.</summary>
public sealed partial class PipelineTests
{
    /// <summary>Checks the selected backend's draw variants, state snapshots and compute programs.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractPipelinesDrawAndDispatchAsync()
    {
        using IDisposable deviceOwner = GpuContractDevice.Create(out IGraphicDevice device);
        using IDisposable foreignOwner = GpuContractDevice.Create(out IGraphicDevice foreign);
        PipelineExercise.CheckForeignDevice(device, foreign);
        Assert.Contains("Pipeline checks passed", await PipelineExercise.RunAsync(device));
        Assert.Contains("Shader binding checks passed", await ShaderBindingExercise.RunAsync(device));
        await ShaderBindingExercise.RunOnlineAsync(device, new SlangShaderCompiler());
    }

    /// <summary>Checks identical Vulkan draws without native graphics pipeline reuse.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanPipelinesWithoutCacheDrawAndDispatchAsync()
    {
        using var device = VulkanDevice.Create(cacheGraphicsPipelines: false);
        Assert.Contains("Pipeline checks passed", await PipelineExercise.RunAsync(device));
        Assert.Contains("Shader binding checks passed", await ShaderBindingExercise.RunAsync(device));
        await ShaderBindingExercise.RunOnlineAsync(device, new SlangShaderCompiler());
    }
}
