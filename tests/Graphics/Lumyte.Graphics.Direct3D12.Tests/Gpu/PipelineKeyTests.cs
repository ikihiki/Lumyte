using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Direct3D12.Tests;

/// <summary>Category-specific test cases.</summary>
public sealed partial class PipelineKeyTests
{
    /// <summary>Rejects oversized public state/pass calls before touching attachment resources.</summary>
    [Trait("Execution", "Gpu")]
    [AgilityFact]
    public void PublicAdmissionRejectsNineAttachments()
    {
        using var device = Direct3D12Device.Create(new() { UseWarp = true, EnableDebugLayer = true });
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
