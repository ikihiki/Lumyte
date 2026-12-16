using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Vulkan;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Deterministic compact Vulkan cache identity and admission contracts.</summary>
public sealed partial class VulkanPipelineKeyTests
{
    /// <summary>Rejects oversized public state/pass calls before touching attachment resources.</summary>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public void PublicAdmissionRejectsNineAttachments()
    {
        using var device = VulkanDevice.Create();
        Assert.InRange(device.Caps.MaxColorAttachments, 1u, 8u);
        using IGraphicsCommandBuffer command = device.CreateCommandBuffer(new());
        Assert.Throws<ArgumentException>(() => command.BeginRenderPass(new() { ColorAttachments = new RenderColorAttachmentDesc[9] }));
        CheckStateAdmission(device, command);
        using var validation = new Lumyte.Graphics.Validation.ValidationDevice(device);
        Assert.Equal(device.Caps.MaxColorAttachments, validation.Caps.MaxColorAttachments);
        using IGraphicsCommandBuffer wrapped = validation.CreateCommandBuffer(new());
        Assert.ThrowsAny<ArgumentException>(() => wrapped.BeginRenderPass(new() { ColorAttachments = new RenderColorAttachmentDesc[9] }));
        CheckStateAdmission(validation, wrapped);
    }
}
