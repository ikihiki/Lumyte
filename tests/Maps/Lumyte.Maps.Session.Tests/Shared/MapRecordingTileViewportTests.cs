using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks session-driven tile drawing with deterministic frame admission and in-memory textures.</summary>
public sealed partial class MapRecordingTests
{
    private static MapTileFrame PumpTiles(MapSession map, MapTileViewport viewport)
    {
        viewport.ReleaseRetired();
        map.Advance();
        MapTileFrame frame = viewport.Advance(new Vector2(10, 20), 1, TextureFormat.Rgba8Srgb);
        viewport.OnFrameSubmitted();
        return frame;
    }

    private static async Task<MapTileFrame> PumpTilesAsync(MapSession map, MapTileViewport viewport, Func<MapTileFrame, bool>? until = null)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (true)
        {
            MapTileFrame frame = PumpTiles(map, viewport);
            if (until?.Invoke(frame) == true)
            {
                return frame;
            }

            Assert.Null(frame.Error);
            if (until is null && frame.IsComplete)
            {
                return frame;
            }

            await Task.Delay(1, deadline.Token);
        }
    }

    private sealed class TransientTileStage : IResourceSourceStage<MapTileContent>
    {
        private readonly Stage _inner = new(false);
        private bool _failed;

        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            if (_failed)
            {
                return _inner.BuildAsync(context, cancellationToken);
            }

            _failed = true;
            return ValueTask.FromException<MapTileContent>(new InvalidDataException("Temporary source failure."));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => _inner.ReleaseAsync(resource);
    }

    private sealed class TileRasterizer(CpuGraphicsDevice device, Func<CancellationToken, Task>? render = null) : IDrawingImageRasterizer2D
    {
        public async Task<(DrawingVirtualImage2D Image, int Regions)> RenderOwnedAsync(DrawingScene2D scene, uint width, uint height, TextureFormat format, DrawingImageReservation2D reservation, Func<CancellationToken, Task> nextFrame, CancellationToken cancellationToken = default)
        {
            using DrawingImageReservation2D owned = reservation.Move();
            await nextFrame(cancellationToken);
            if (render is not null)
            {
                await render(cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();
            return (owned.Publish(device.CreateTexture(new() { Width = width, Height = height, Format = format, Usage = TextureUsage.Sampled })), 1);
        }
    }
}
