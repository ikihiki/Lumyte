using Lumyte.Graphics.Abstractions;

namespace Lumyte.Maps.Mvt;

/// <summary>Explicit glyph upload operation retaining staging and destination resources until confirmed GPU completion.</summary>
public sealed class MapLibreGlyphUpload : IAsyncDisposable
{
    private readonly MapLibreGlyphAtlas _atlas;
    private readonly IGraphicDevice _device;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IGraphicsTexture? _texture;
    private IGraphicsTextureView? _view;
    private IGraphicsSampler? _sampler;
    private IGraphicsBuffer<byte>? _staging;
    private IGraphicsCommandBuffer? _commands;
    private IGraphicsSubmission? _submission;
    private bool _stopped;
    private bool _transferred;

    private MapLibreGlyphUpload(MapLibreGlyphAtlas atlas, IGraphicDevice device)
    {
        _atlas = atlas;
        _device = device;
    }

    /// <summary>Allocates and submits a bounded upload outside frame recording.</summary>
    /// <param name="device">Borrowed graphics device; must outlive this operation and returned atlas owner.</param>
    /// <param name="atlas">Immutable explicit-encoding CPU atlas.</param>
    /// <param name="maxPreparationBytes">Atlas retention plus padded CPU/staging and destination allocation charges.</param>
    /// <param name="cancellationToken">Cancellation before submission; after submission use CompleteAsync to cancel only the wait.</param>
    /// <returns>Owned operation; dispose even when completion fails or is cancelled.</returns>
    public static async Task<MapLibreGlyphUpload> StartAsync(IGraphicDevice device, MapLibreGlyphAtlas atlas, long maxPreparationBytes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(atlas);
        cancellationToken.ThrowIfCancellationRequested();
        uint alignment = device.GetTextureCopyLayout(TextureFormat.Rgba8Unorm).BytesPerRowAlignment;
        if (alignment == 0)
        {
            throw new NotSupportedException("Texture copy row alignment must be positive.");
        }

        long rowBytes = checked(atlas.Width * 4L);
        long pitch = checked(((rowBytes + alignment - 1) / alignment) * alignment);
        long size = checked(pitch * atlas.Height);
        long charge = checked(atlas.RetainedBytes + (2 * size) + (rowBytes * atlas.Height) + 4096);
        if (pitch > uint.MaxValue || size > int.MaxValue || charge > maxPreparationBytes)
        {
            throw new InvalidOperationException("Glyph upload preparation budget exceeded.");
        }

        var operation = new MapLibreGlyphUpload(atlas, device);
        try
        {
            byte[] padded = new byte[(int)size];
            for (int y = 0; y < atlas.Height; y++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                atlas.Pixels.AsSpan(y * atlas.Width * 4, atlas.Width * 4).CopyTo(padded.AsSpan(checked((int)(y * pitch))));
            }

            operation._texture = device.CreateTexture(new() { Width = (uint)atlas.Width, Height = (uint)atlas.Height, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.CopyDestination | TextureUsage.Sampled });
            operation._staging = device.CreateBuffer<byte>(new() { Count = (ulong)size, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload });
            await operation._staging.MapAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                operation._staging.CopyFrom(padded);
            }
            finally
            {
                operation._staging.Unmap();
            }

            cancellationToken.ThrowIfCancellationRequested();
            operation._commands = device.CreateCommandBuffer(new());
            var read = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyRead);
            var write = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyWrite);
            operation._commands.Barrier(new BufferBarrierDesc<byte> { Buffer = operation._staging.SliceElements(0, operation._staging.Count), Before = new(PipelineStage.Host, ResourceAccess.HostWrite), After = read });
            operation._commands.Barrier(new TextureBarrierDesc { Texture = operation._texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.Undefined, AfterState = TextureState.CopyDestination, Before = default, After = write });
            operation._commands.CopyBufferToTexture(new() { Buffer = operation._staging.SliceElements(0, operation._staging.Count), BytesPerRow = (uint)pitch, RowsPerImage = (uint)atlas.Height }, new() { Texture = operation._texture, Width = (uint)atlas.Width, Height = (uint)atlas.Height });
            operation._commands.Barrier(new TextureBarrierDesc { Texture = operation._texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.CopyDestination, AfterState = TextureState.Sampled, Before = write, After = new(PipelineStage.VertexShader | PipelineStage.FragmentShader | PipelineStage.ComputeShader, ResourceAccess.ShaderRead) });
            operation._commands.Finish();
            cancellationToken.ThrowIfCancellationRequested();
            operation._submission = device.Queue.Submit([operation._commands]);
            return operation;
        }
        catch
        {
            await operation.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Confirms upload completion and transfers destination ownership exactly once.</summary>
    /// <param name="cancellationToken">Cancels the wait, never the submitted GPU work or operation ownership.</param>
    /// <returns>Atlas owner retaining the original consuming-use and stop/drain contracts.</returns>
    public async Task<MapSpriteAtlasOwner> CompleteAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_stopped || _transferred, this);
            await _submission!.WaitAsync(cancellationToken).ConfigureAwait(false);
            if (_submission.Status != SubmissionStatus.Completed)
            {
                throw new InvalidOperationException("Upload completion was not confirmed.");
            }

            _view ??= _texture!.CreateView();
            _sampler ??= _device.CreateSampler(new() { MinFilter = FilterMode.Linear, MagFilter = FilterMode.Linear, MipmapFilter = FilterMode.Nearest });
            var owner = MapSpriteAtlasOwner.AdoptSdfUploaded(_texture!, _view, _sampler, _atlas.Manifest, _atlas.Encoding);
            _texture = null;
            _view = null;
            _sampler = null;
            _transferred = true;
            return owner;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Waits without cancellation before releasing staging; failed waits retain resources for retry.</summary>
    /// <returns>Completion after submitted work is confirmed and every untransferred allocation is released.</returns>
    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _stopped = true;
            if (_submission is not null)
            {
                await _submission.WaitAsync().ConfigureAwait(false);
                if (_submission.Status != SubmissionStatus.Completed)
                {
                    throw new InvalidOperationException("Upload retirement requires confirmed completion.");
                }

                _submission.Dispose();
                _submission = null;
            }

            _commands?.Dispose();
            _commands = null;
            _staging?.Dispose();
            _staging = null;
            _view?.Dispose();
            _view = null;
            _sampler?.Dispose();
            _sampler = null;
            _texture?.Dispose();
            _texture = null;
        }
        finally
        {
            _gate.Release();
        }
    }
}
