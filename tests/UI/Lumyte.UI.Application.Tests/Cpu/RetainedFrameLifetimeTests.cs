using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Lumyte.Tests;
using Xunit;
using static Lumyte.UI.CoreCompose;

namespace Lumyte.UI.Application.Tests;

/// <summary>Checks retained visual ownership using a non-rasterizing managed device.</summary>
public sealed partial class HostedRetainedCommandTests
{
    /// <summary>Checks staged preparation and visual-image updates use retained owners.</summary>
    /// <returns>The asynchronous CPU verification.</returns>
    [Fact]
    public async Task CandidateAndVisualLayersReleaseRetainedFramesAsync()
    {
        using var device = new CpuGraphicsDevice();
        using var presenter = new UiHostPresenter(device, default);
        using var surface = new UiSurface(Rectangle(fill: new SRgba<float>(1, 0, 0, 1)));
        surface.SetViewport(new(16, 16));
        using UiDrawingScene2D retained = surface.CreateDrawingScene();
        retained.Update();
        using DrawingSnapshot2D candidate = retained.Scene.CaptureSnapshot();
        await presenter.PrepareCandidateAsync(candidate, 16, 16);
        var canvas = new Fake2D();
        canvas.Begin();
        surface.Record(canvas);
        DrawList2D fragment = canvas.End();
        using var reservation = new Reservation();
        using UiVisualSnapshot? image = await presenter.CaptureVisualAsync(fragment, 16, 16, reservation);
        Assert.NotNull(image);
        Assert.False(reservation.Released);
        await presenter.UpdateVisualAsync(image, fragment, []);
        await presenter.DrainVisualsAsync();
        image.Dispose();
        Assert.True(reservation.Released);
    }
}
