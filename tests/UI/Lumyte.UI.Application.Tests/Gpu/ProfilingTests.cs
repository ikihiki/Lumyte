using System.Diagnostics.Tracing;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Tests;
using Lumyte.Graphics.Wgpu;
using Xunit;
using static Lumyte.UI.CoreCompose;

namespace Lumyte.UI.Application.Tests;

/// <summary>Category-specific test cases.</summary>
public sealed partial class ProfilingTests
{
    /// <summary>Checks real presenter terminal counters, owner relation and confirmed retirement.</summary>
    /// <returns>The verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task PresenterTerminalCountersAndOwnerRelationAreUniqueAsync()
    {
        using var listener = new Capture((EventKeywords)7);
        using var device = WgpuDevice.Create();
        using var presenter = new UiHostPresenter(device, default);
        using var surface = new UiSurface(Panel());
        surface.SetViewport(new(16, 16));
        using UiDrawingScene2D retained = surface.CreateDrawingScene();
        retained.Update();
        using DrawingSnapshot2D scene = retained.Scene.CaptureSnapshot();
        var owner = Guid.NewGuid();
        using var swapchain = new TimeoutSwapchain();
        Assert.Equal(SurfaceStatus.Timeout, await presenter.DrawAsync(swapchain, scene, owner));
        await presenter.DrainAsync(owner);
        await presenter.ReleaseAfterDeviceRetirementAsync();
        foreach (int stage in new[] { 8, 21, 23 })
        {
            Event end = Assert.Single(listener.Events, item => item.Id == 2 && (int)item.Payload[4]! == stage);
            Event count = Assert.Single(listener.Events, item => item.Id == 3 && Equals(item.Payload[2], end.Payload[2]) && (int)item.Payload[5]! == 15);
            Assert.Equal(0L, count.Payload[6]);
        }

        Event drain = Assert.Single(listener.Events, item => item.Id == 1 && (int)item.Payload[4]! == 21);
        Assert.Single(listener.Events, item => item.Id == 10 && Equals(item.Payload[0], drain.Payload[2]) && Equals(item.Payload[1], owner));
    }
}
