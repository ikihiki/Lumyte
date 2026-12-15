using Lumyte.Graphics.Samples;
using Xunit;

namespace Lumyte.Graphics.Direct3D12.Tests;

/// <summary>Category-specific test cases.</summary>
public sealed partial class ParityTests
{
    /// <summary>Checks transfer, texture, sampler, argument, render, compute, indirect and semaphore parity.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Trait("Execution", "Gpu")]
    [AgilityFact]
    public async Task SharedVulkanExercisesAsync()
    {
        using var device = Direct3D12Device.Create(new() { UseWarp = true, EnableDebugLayer = true });
        _ = await BufferExercise.RunAsync(device);
        _ = TextureExercise.Run(device);
        _ = SamplerExercise.Run(device);
        _ = ArgumentTableExercise.Run(device);
        _ = ShaderExercise.Run(device);
        _ = await CommandExercise.RunAsync(device);
        _ = await PipelineExercise.RunAsync(device);
        _ = await ShaderBindingExercise.RunAsync(device);
        _ = await AdvancedCommandExercise.RunAsync(device);
        _ = await SemaphoreExercise.RunAsync(device);
        _ = await RenderGraphExercise.RunAsync(device);
    }

    /// <summary>Exercises partial compilation and state variants only on explicitly enabled hardware.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Trait("Execution", "Gpu")]
    [PartialProgramsFact]
    public async Task PreviewPartialProgramsAsync()
    {
        using var device = Direct3D12Device.Create(new() { EnablePartialGraphicsPrograms = true, EnableDebugLayer = true });
        Assert.True(device.PartialGraphicsProgramsEnabled);
        _ = await PipelineExercise.RunAsync(device);
        _ = await AdvancedCommandExercise.RunAsync(device);
    }
}
