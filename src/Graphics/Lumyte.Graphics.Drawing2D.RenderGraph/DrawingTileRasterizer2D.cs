using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Renders an entire local scene into an independently owned, sampleable image.</summary>
/// <remarks>
/// Serialize calls on one worker. Prepare the scene in image pixel coordinates before calling.
/// The worker retains a scratch attachment for complex scenes across calls. Output images and
/// this attachment are allocated separately from the renderer's session budget.
/// </remarks>
public sealed class DrawingTileRasterizer2D : IDrawingTileCompositor2D, IAsyncDisposable
{
    private static readonly BarrierScope _sample = new(PipelineStage.VertexShader | PipelineStage.FragmentShader, ResourceAccess.ShaderRead);
    private static readonly BarrierScope _copy = new(PipelineStage.Copy, ResourceAccess.CopyRead);
    private readonly IGraphicDevice _device;
    private readonly GraphicsPipelineSession _session;
    private readonly DrawingPipelineResources2D _resources;
    private readonly DrawingRenderer2D _renderer;
    private readonly Definition _definition;
    private DrawingImageCompositor2D? _compositor;
    private DrawingTarget2D? _scratch;
    private IGraphicsTexture? _unpublished;
    private bool _busy;
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="DrawingTileRasterizer2D"/> class.</summary>
    /// <param name="device">The borrowed graphics device.</param>
    /// <param name="pipeline">The drawing component selection to freeze for this worker.</param>
    /// <param name="maxResidentBytes">The positive session storage budget in bytes.</param>
    public DrawingTileRasterizer2D(IGraphicDevice device, DrawingPipelineBuilder2D pipeline, long maxResidentBytes)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(pipeline);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxResidentBytes);
        _device = device;
        _session = new(device, new GraphicsSessionLayoutBuilder().Build(), new() { MaxResidentBytes = maxResidentBytes });
        _renderer = pipeline.Build(_session);
        _resources = new(device);
        _definition = new(_renderer, _resources);
    }

    /// <summary>Draws the complete image, pacing expensive scenes across multiple submissions.</summary>
    /// <param name="scene">A scene in local pixels, borrowed through completion.</param>
    /// <param name="width">The positive image width in pixels.</param>
    /// <param name="height">The positive image height in pixels.</param>
    /// <param name="format">A renderable, sampleable color format.</param>
    /// <param name="nextFrame">An asynchronous admission callback awaited before each GPU submission.</param>
    /// <param name="cancellationToken">Cancels preparation and discards partial results after submitted work drains.</param>
    /// <returns>The caller-owned image in sampled state and the number of rendered regions.</returns>
    public Task<(IGraphicsTexture Image, int Regions)> RenderAsync(DrawingScene2D scene, uint width, uint height, TextureFormat format, Func<CancellationToken, Task> nextFrame, CancellationToken cancellationToken = default)
        => RenderCoreAsync(scene, width, height, format, nextFrame, null, cancellationToken);

    /// <inheritdoc/>
    public Task<(IGraphicsTexture Image, int Regions)> RenderOverAsync(DrawingScene2D scene, IGraphicsTexture background, TextureFormat format, Func<CancellationToken, Task> nextFrame, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(background);
        return RenderCoreAsync(scene, background.Width, background.Height, format, nextFrame, background, cancellationToken);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_busy)
        {
            throw new InvalidOperationException("Finish rendering before disposing the tile rasterizer.");
        }

        if (!_disposed)
        {
            if (_unpublished is not null)
            {
                await DiscardAsync().ConfigureAwait(false);
            }

            _compositor?.Dispose();
            _renderer.Dispose();
            await _session.DisposeAsync().ConfigureAwait(false);
            _resources.Dispose();
            _scratch?.Image.Texture.Dispose();
            _scratch = null;
            _disposed = true;
        }
    }

    private async Task<(IGraphicsTexture Image, int Regions)> RenderCoreAsync(DrawingScene2D scene, uint width, uint height, TextureFormat format, Func<CancellationToken, Task> nextFrame, IGraphicsTexture? background, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(nextFrame);
        ArgumentOutOfRangeException.ThrowIfZero(width);
        ArgumentOutOfRangeException.ThrowIfZero(height);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(width, _device.Caps.MaxTextureDimension2D);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(height, _device.Caps.MaxTextureDimension2D);
        cancellationToken.ThrowIfCancellationRequested();
        if (_busy)
        {
            throw new InvalidOperationException("Tile rasterization calls must not overlap.");
        }

        _busy = true;
        try
        {
            if (_unpublished is not null)
            {
                await DiscardAsync().ConfigureAwait(false);
            }

            using DrawingSceneReadLease2D read = scene.Borrow();
            IReadOnlyList<DrawingSceneEntry2D> entries = ((IDrawingSceneSource2D)read).Entries;
            ScissorRect[] regions = background is null ? DrawingTilePartition2D.Plan(width, height, entries, cancellationToken) : [new(0, 0, width, height)];
            if (background is not null)
            {
                _compositor ??= new(_device);
            }

            HashSet<DrawingNodeId2D>? nodes = regions.Length > 1 ? entries.Select(entry => entry.Node).ToHashSet() : null;
            var description = new TextureDesc
            {
                Width = width,
                Height = height,
                Format = format,
                Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled | TextureUsage.CopySource | TextureUsage.CopyDestination,
            };
            IGraphicsTexture image = _device.CreateTexture(description);
            _unpublished = image;
            try
            {
                if (nodes is not null)
                {
                    // The scanline renderer derives its local coverage scale from the
                    // attachment extent. Keep the full resolution even for a small scissor.
                    EnsureScratch(width, height, format);
                }

                for (int i = 0; i < regions.Length; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await nextFrame(cancellationToken).ConfigureAwait(false);
                    cancellationToken.ThrowIfCancellationRequested();
                    ScissorRect area = regions[i];
                    DrawingTarget2D? tile = nodes is null ? null : _scratch! with { PixelOrigin = new(area.X, area.Y) };
                    var output = new DrawingTarget2D
                    {
                        Description = description,
                        Image = new(image, i == 0 ? TextureState.Undefined : TextureState.Sampled, i == 0 ? default : _sample),
                        LoadOp = i == 0 ? AttachmentLoadOp.Clear : AttachmentLoadOp.Load,
                    };
                    await _session.ExecuteLabeledAsync(_definition, new Input(read, output, tile, area, nodes, background, _compositor), "drawing2d-tile", cancellationToken).ConfigureAwait(false);
                    if (tile is not null && tile.Image.InitialState == TextureState.Undefined)
                    {
                        _scratch = tile with { Image = new(tile.Image.Texture, TextureState.CopySource, _copy) };
                    }
                }

                cancellationToken.ThrowIfCancellationRequested();
            }
            catch
            {
                await DiscardAsync().ConfigureAwait(false);
                throw;
            }

            // Release attachment views and the borrowed scene before allowing immediate output eviction.
            await _session.ResetAsync().ConfigureAwait(false);
            _unpublished = null;
            return (image, regions.Length);
        }
        finally
        {
            _busy = false;
        }
    }

    private void EnsureScratch(uint width, uint height, TextureFormat format)
    {
        if (_scratch is { } prior && prior.Description.Format == format && prior.Description.Width >= width && prior.Description.Height >= height)
        {
            return;
        }

        _scratch?.Image.Texture.Dispose();
        _scratch = null;
        var description = new TextureDesc { Width = width, Height = height, Format = format, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
        _scratch = new()
        {
            Description = description,
            Image = new(_device.CreateTexture(description), TextureState.Undefined, default),
            LoadOp = AttachmentLoadOp.Clear,
        };
    }

    private async ValueTask DiscardAsync()
    {
        // A failed submission can leave the scratch state unknown. Drain without the caller's token.
        await _session.ResetAsync().ConfigureAwait(false);
        _scratch?.Image.Texture.Dispose();
        _scratch = null;
        _unpublished?.Dispose();
        _unpublished = null;
    }

    private readonly record struct Input(DrawingSceneReadLease2D Scene, DrawingTarget2D Output, DrawingTarget2D? Tile, ScissorRect Area, HashSet<DrawingNodeId2D>? Nodes, IGraphicsTexture? Background, DrawingImageCompositor2D? Compositor);

    private sealed class Definition(DrawingRenderer2D renderer, DrawingPipelineResources2D resources) : IGraphicsPipelineDefinition<Input>
    {
        public void AppendTo(GraphicsPipelineBuilder builder, Input input, CancellationToken cancellationToken = default)
        {
            if (input.Tile is { } tile)
            {
                renderer.AppendTile(builder, input.Scene, tile, input.Output, input.Area, input.Nodes!, resources, cancellationToken);
            }
            else
            {
                DrawingTarget2D output = input.Output;
                if (input.Background is { } background)
                {
                    var bounds = new Rect2D(0, 0, background.Width, background.Height);
                    input.Compositor!.AppendTo(builder, background, output, bounds, bounds);
                    output = output with { LoadOp = AttachmentLoadOp.Load };
                }

                renderer.AppendSampleable(builder, input.Scene, output, resources, cancellationToken);
            }
        }
    }
}
