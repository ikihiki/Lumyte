using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Maps;

/// <summary>Explicit sprite upload operation retaining staging and destination resources until confirmed GPU completion.</summary>
public sealed class MapSpriteUpload : IAsyncDisposable
{
    private readonly MapLibreSpriteManifest _manifest;
    private readonly MapSpriteSdfEncoding? _encoding;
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
    private bool _completionConfirmed;

    private MapSpriteUpload(MapLibreSpriteManifest manifest, MapSpriteSdfEncoding? encoding, IGraphicDevice device)
    {
        _manifest = manifest;
        _encoding = encoding;
        _device = device;
    }

    /// <summary>Submits an owned text distance atlas with its exact descriptors and encoding, without copying its immutable pixels.</summary>
    /// <param name="device">Borrowed device that outlives the upload and consuming atlas owner.</param>
    /// <param name="atlas">Immutable prepared text fields; generation retention is charged conservatively during upload.</param>
    /// <param name="maxPreparationBytes">Combined source, padded staging and destination reservation limit.</param>
    /// <param name="cancellationToken">Stops preparation before submission; completion waits have independent cancellation.</param>
    /// <returns>Retryable upload operation; complete to transfer ownership and dispose to drain staging resources.</returns>
    public static Task<MapSpriteUpload> StartAsync(IGraphicDevice device, MapLibreTextDistanceAtlas atlas, long maxPreparationBytes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(atlas);
        cancellationToken.ThrowIfCancellationRequested();
        long sourceBytes = Math.Max(atlas.PreparationBytes, checked(atlas.Pixels.Length + atlas.Manifest.EstimatedMetadataBytes));
        ReadOnlyMemory<byte> pixels = ImmutableCollectionsMarshal.AsArray(atlas.Pixels)!;
        return StartAsync(device, atlas.Manifest, pixels, sourceBytes, maxPreparationBytes, atlas.Encoding, cancellationToken);
    }

    /// <summary>Allocates and submits a bounded upload outside frame recording.</summary>
    /// <param name="device">Borrowed graphics device; must outlive this operation and returned atlas owner.</param>
    /// <param name="manifest">Immutable descriptors; all entries must match the selected color or SDF mode.</param>
    /// <param name="rgba">Straight-alpha RGBA8 source; do not modify until this call completes.</param>
    /// <param name="sourceRetainedBytes">Conservative caller-owned source retention, at least pixels plus manifest metadata.</param>
    /// <param name="maxPreparationBytes">Atlas retention plus padded CPU/staging and destination allocation charges.</param>
    /// <param name="encoding">Explicit SDF encoding, or null for sRGB color sprites.</param>
    /// <param name="cancellationToken">Cancellation before submission; after submission use CompleteAsync to cancel only the wait.</param>
    /// <returns>Owned operation; dispose even when completion fails or is cancelled.</returns>
    public static async Task<MapSpriteUpload> StartAsync(IGraphicDevice device, MapLibreSpriteManifest manifest, ReadOnlyMemory<byte> rgba, long sourceRetainedBytes, long maxPreparationBytes, MapSpriteSdfEncoding? encoding = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(manifest);
        if (manifest.RequiredRgbaBytes != rgba.Length || sourceRetainedBytes < rgba.Length + manifest.EstimatedMetadataBytes ||
            manifest.Entries.Values.Any(entry => entry.IsSdf != (encoding is not null)))
        {
            throw new ArgumentException("Sprite pixels, source reservation or homogeneous SDF encoding are invalid.");
        }

        TextureFormat format = encoding is null ? TextureFormat.Rgba8Srgb : TextureFormat.Rgba8Unorm;
        cancellationToken.ThrowIfCancellationRequested();
        uint alignment = device.GetTextureCopyLayout(format).BytesPerRowAlignment;
        if (alignment == 0)
        {
            throw new NotSupportedException("Texture copy row alignment must be positive.");
        }

        long rowBytes = checked(manifest.Width * 4L);
        long pitch = checked(((rowBytes + alignment - 1) / alignment) * alignment);
        long size = checked(pitch * manifest.Height);
        long charge = checked(sourceRetainedBytes + (2 * size) + (rowBytes * manifest.Height) + 4096);
        if (pitch > uint.MaxValue || size > int.MaxValue || charge > maxPreparationBytes)
        {
            throw new InvalidOperationException("Sprite upload preparation budget exceeded.");
        }

        var operation = new MapSpriteUpload(manifest, encoding, device);
        try
        {
            byte[] padded = new byte[(int)size];
            for (int y = 0; y < manifest.Height; y++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                rgba.Span.Slice(y * manifest.Width * 4, manifest.Width * 4).CopyTo(padded.AsSpan(checked((int)(y * pitch))));
            }

            operation._texture = device.CreateTexture(new() { Width = (uint)manifest.Width, Height = (uint)manifest.Height, Format = format, Usage = TextureUsage.CopyDestination | TextureUsage.Sampled });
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
            operation._commands.CopyBufferToTexture(new() { Buffer = operation._staging.SliceElements(0, operation._staging.Count), BytesPerRow = (uint)pitch, RowsPerImage = (uint)manifest.Height }, new() { Texture = operation._texture, Width = (uint)manifest.Width, Height = (uint)manifest.Height });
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
            await ConfirmCompletionAsync(cancellationToken).ConfigureAwait(false);

            _view ??= _texture!.CreateView();
            _sampler ??= _device.CreateSampler(new() { MinFilter = _encoding is null ? FilterMode.Nearest : FilterMode.Linear, MagFilter = _encoding is null ? FilterMode.Nearest : FilterMode.Linear, MipmapFilter = FilterMode.Nearest });
            MapSpriteAtlasOwner owner = _encoding is null ? MapSpriteAtlasOwner.AdoptUploaded(_texture!, _view, _sampler, _manifest)
                : MapSpriteAtlasOwner.AdoptSdfUploaded(_texture!, _view, _sampler, _manifest, _encoding);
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
                await ConfirmCompletionAsync(CancellationToken.None).ConfigureAwait(false);
                if (_submission.Status != SubmissionStatus.Disposed)
                {
                    _submission.Dispose();
                }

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

    private async ValueTask ConfirmCompletionAsync(CancellationToken cancellationToken)
    {
        if (_completionConfirmed)
        {
            return;
        }

        await _submission!.WaitAsync(cancellationToken).ConfigureAwait(false);
        if (_submission.Status != SubmissionStatus.Completed)
        {
            throw new InvalidOperationException("Upload completion was not confirmed.");
        }

        _completionConfirmed = true;
    }
}
