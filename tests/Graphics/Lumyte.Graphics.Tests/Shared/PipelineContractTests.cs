using System.Reflection;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks managed rasterization contracts without creating a GPU device.</summary>
public sealed partial class PipelineContractTests
{
    private static object Validate(string backend, GraphicsRenderStateDesc state, DeviceCaps caps)
    {
        Assembly assembly = backend == "Vulkan" ? typeof(VulkanDevice).Assembly : typeof(WgpuDevice).Assembly;
        Type validation = assembly.GetType("Lumyte.Graphics." + backend + ".PipelineValidation", throwOnError: true)!;
        return validation.GetMethod("State", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [state, caps])!;
    }
}
