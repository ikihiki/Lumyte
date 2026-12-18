using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>Renders tile-local scenes through Drawing2D without a render graph or pipeline session.</summary>
/// <remarks>Serialize calls. Failed or uncertain submissions retain their resources until completion or explicit device retirement.</remarks>
public sealed class DirectDrawingTileRasterizer2D : IDrawingTileRasterizer2D, IDrawingImageRasterizer2D, IAsyncDisposable
{
    private readonly IGraphicDevice _device;
    private readonly Renderer2D _renderer;
    private DrawingImageReservation2D? _reservation;
    private IGraphicsTexture? _image;
    private IGraphicsTextureView? _view;
    private PreparedDrawingFrame2D? _frame;
    private IGraphicsCommandBuffer? _commands;
    private IGraphicsSubmission? _submission;
    private bool _recordAttempted;
    private bool _submitAttempted;
    private bool _busy;
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="DirectDrawingTileRasterizer2D"/> class.</summary>
    /// <param name="device">The borrowed device, kept alive through all outstanding work.</param>
    /// <param name="retention">Bounds for renderer retention, not a driver-wide allocation limit.</param>
    public DirectDrawingTileRasterizer2D(IGraphicDevice device, DrawingRetentionOptions2D? retention = null)
    {
        ArgumentNullException.ThrowIfNull(device);
        retention?.Validate();
        _device = device;
        _renderer = new(device, DrawingCommandRenderers2D.CreateDefault(), retentionOptions: retention);
    }

    /// <inheritdoc/>
    public Task<(IGraphicsTexture Image, int Regions)> RenderAsync(DrawingScene2D scene, uint width, uint height, TextureFormat format, Func<CancellationToken, Task> nextFrame, CancellationToken cancellationToken = default)
        => RenderCoreAsync(scene, width, height, format, nextFrame, cancellationToken, null);

    /// <summary>Renders an image while retaining its reservation through uncertain submission outcomes.</summary>
    /// <param name="scene">The immutable scene borrowed until this call completes.</param>
    /// <param name="width">Output width.</param>
    /// <param name="height">Output height.</param>
    /// <param name="format">Output color format.</param>
    /// <param name="reservation">Ownership transfers on invocation, including rejected or cancelled calls.</param>
    /// <param name="nextFrame">Submission admission callback.</param>
    /// <param name="cancellationToken">Cancels unpublished work without authorizing premature resource release.</param>
    /// <returns>The completed cache-owner image and rendered region count.</returns>
    public async Task<(DrawingVirtualImage2D Image, int Regions)> RenderOwnedAsync(DrawingScene2D scene, uint width, uint height, TextureFormat format, DrawingImageReservation2D reservation, Func<CancellationToken, Task> nextFrame, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reservation);
        DrawingImageReservation2D owned = reservation.Move();
        try
        {
            (IGraphicsTexture image, int regions) = await RenderCoreAsync(scene, width, height, format, nextFrame, cancellationToken, owned).ConfigureAwait(false);
            try
            {
                return (owned.Publish(image), regions);
            }
            catch
            {
                image.Dispose();
                throw;
            }
        }
        catch
        {
            // An adopted reservation remains with quarantined native work. Rejected calls
            // and completed cleanup can return the otherwise unpublished reservation.
            if (!ReferenceEquals(_reservation, owned))
            {
                owned.Dispose();
            }

            throw;
        }
    }

    /// <summary>Releases quarantined work after the owner has confirmed the device generation can no longer execute it.</summary>
    /// <remarks>This assertion is not a timeout or cancellation escape hatch. Retire the native device before calling.</remarks>
    public void ReleaseAfterDeviceRetirement()
    {
        if (_busy)
        {
            throw new InvalidOperationException("Finish the active call before retiring its device.");
        }

        _commands?.Dispose();
        _commands = null;
        _frame?.ReleaseAfterDeviceRetirement();
        _frame = null;
        ReleaseResources();
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_busy)
        {
            throw new InvalidOperationException("Finish rendering before disposing the worker.");
        }

        if (!_disposed)
        {
            await DrainAsync().ConfigureAwait(false);
            _renderer.Dispose();
            _disposed = true;
        }
    }

    private async Task<(IGraphicsTexture Image, int Regions)> RenderCoreAsync(DrawingScene2D scene, uint width, uint height, TextureFormat format, Func<CancellationToken, Task> nextFrame, CancellationToken cancellationToken, DrawingImageReservation2D? reservation)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(nextFrame);
        ArgumentOutOfRangeException.ThrowIfZero(width);
        ArgumentOutOfRangeException.ThrowIfZero(height);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(width, _device.Caps.MaxTextureDimension2D);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(height, _device.Caps.MaxTextureDimension2D);
        if (reservation is not null && DrawingImageBudget2D.EstimateBytes(width, height, format) > reservation.Bytes)
        {
            throw new ArgumentException("Reserve the output image charge before allocating it.", nameof(reservation));
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (_busy)
        {
            throw new InvalidOperationException("Tile rasterization calls must not overlap.");
        }

        _busy = true;
        try
        {
            await DrainAsync().ConfigureAwait(false);
            _reservation = reservation;
            using DrawingSceneReadLease2D read = scene.Borrow();
            _image = _device.CreateTexture(new()
            {
                Width = width,
                Height = height,
                Format = format,
                Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled | TextureUsage.CopySource,
            });
            _view = _image.CreateView();
            _frame = await _renderer.PrepareAsync(read, new() { View = _view, LoadOp = AttachmentLoadOp.Clear }, cancellationToken).ConfigureAwait(false);
            await nextFrame(cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            _commands = _device.CreateCommandBuffer(new());
            var color = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorWrite);
            _commands.Barrier(new TextureBarrierDesc
            {
                Texture = _image,
                Range = new(0, 1, 0, 1),
                BeforeState = TextureState.Undefined,
                Before = default,
                AfterState = TextureState.ColorAttachment,
                After = color,
            });
            _recordAttempted = true;
            _frame.Record(_commands);
            _commands.Barrier(new TextureBarrierDesc
            {
                Texture = _image,
                Range = new(0, 1, 0, 1),
                BeforeState = TextureState.ColorAttachment,
                AfterState = TextureState.Sampled,
                Before = color,
                After = new(PipelineStage.VertexShader | PipelineStage.FragmentShader, ResourceAccess.ShaderRead),
            });
            _commands.Finish();
            _submitAttempted = true;
            _submission = _device.Queue.Submit([_commands]);
            _frame.AttachSubmission(_submission);
            await _submission.WaitAsync().ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            IGraphicsTexture image = _image;
            await DrainAsync(publish: true).ConfigureAwait(false);
            return (image, 1);
        }
        catch (Exception failure)
        {
            try
            {
                await DrainAsync().ConfigureAwait(false);
            }
            catch (Exception cleanup)
            {
                throw new AggregateException("Tile rendering failed and its resources remain quarantined.", failure, cleanup);
            }

            throw;
        }
        finally
        {
            // Failure keeps the owned resources reachable. A subsequent call or DisposeAsync
            // retries confirmed waits; a throwing Submit never authorizes reclamation.
            _busy = false;
        }
    }

    private async ValueTask DrainAsync(bool publish = false)
    {
        if (_submitAttempted && _submission is null)
        {
            throw new InvalidOperationException("Submission acceptance is unknown; confirm device retirement before releasing this worker.");
        }

        if (_submission is not null)
        {
            await _submission.WaitAsync().ConfigureAwait(false);
        }

        _commands?.Dispose();
        _commands = null;
        if (_frame is not null)
        {
            if (_submission is not null)
            {
                _frame.Retire();
            }
            else if (_recordAttempted)
            {
                _frame.AbortUnsubmitted();
            }
            else
            {
                _frame.Dispose();
            }

            _frame = null;
        }

        ReleaseResources(publish);
        if (publish)
        {
            _image = null;
            _reservation = null;
        }
    }

    private void ReleaseResources(bool publish = false)
    {
        _submission?.Dispose();
        _submission = null;
        _view?.Dispose();
        _view = null;
        if (!publish)
        {
            _image?.Dispose();
            _image = null;
            _reservation?.Dispose();
            _reservation = null;
        }

        _recordAttempted = false;
        _submitAttempted = false;
    }
}
