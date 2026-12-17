using Lumyte.Graphics.Abstractions;

namespace Lumyte.Documentation.Examples;

/// <summary>Owns one small sampled texture for the lifetime of a drawing lesson.</summary>
/// <param name="width">Width in texels.</param>
/// <param name="height">Height in texels.</param>
/// <param name="format">Storage format of the unpadded rows.</param>
/// <param name="pixels">Tightly packed pixels in row order.</param>
/// <param name="filter">Minification and magnification filter.</param>
public sealed class PreviewTexture2D(uint width, uint height, TextureFormat format, byte[] pixels, FilterMode filter) : IDisposable
{
    private IGraphicsTexture? _texture;
    private IGraphicsTextureView? _view;
    private IGraphicsSampler? _sampler;

    /// <summary>Gets the original texels for device-independent example checks.</summary>
    public ReadOnlyMemory<byte> Pixels => pixels;

    /// <summary>Gets the borrowed view after the first upload.</summary>
    public IGraphicsTextureView View => _view ?? throw new InvalidOperationException("Upload the sample texture before recording.");

    /// <summary>Gets the borrowed sampler after the first upload.</summary>
    public IGraphicsSampler Sampler => _sampler ?? throw new InvalidOperationException("Upload the sample texture before recording.");

    /// <inheritdoc/>
    public void Dispose()
    {
        _sampler?.Dispose();
        _view?.Dispose();
        _texture?.Dispose();
        _sampler = null;
        _view = null;
        _texture = null;
    }

    internal async Task PrepareAsync(IGraphicDevice device)
    {
        if (_view is not null)
        {
            return;
        }

        TextureCopyLayout layout = device.GetTextureCopyLayout(format);
        uint rowBytes = checked(width * layout.BytesPerTexel);
        uint alignment = layout.BytesPerRowAlignment;
        uint pitch = checked(((rowBytes + alignment - 1) / alignment) * alignment);
        if (pixels.Length != checked(rowBytes * height))
        {
            throw new InvalidOperationException("Unexpected sample texture length.");
        }

        byte[] rows = new byte[checked(pitch * height)];
        for (uint y = 0; y < height; y++)
        {
            pixels.AsSpan((int)(y * rowBytes), (int)rowBytes).CopyTo(rows.AsSpan((int)(y * pitch)));
        }

        using IGraphicsBuffer<byte> upload = device.CreateBuffer<byte>(new() { Count = (ulong)rows.Length, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload });
        await upload.MapAsync();
        upload.CopyFrom(rows);
        upload.Unmap();
        try
        {
            _texture = device.CreateTexture(new() { Width = width, Height = height, Format = format, Usage = TextureUsage.Sampled | TextureUsage.CopyDestination });
            var write = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyWrite);
            using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
            commands.Barrier(new BufferBarrierDesc<byte>
            {
                Buffer = upload.SliceElements(0, upload.Count),
                Before = new(PipelineStage.Host, ResourceAccess.HostWrite),
                After = new(PipelineStage.Copy, ResourceAccess.CopyRead),
            });
            commands.Barrier(new TextureBarrierDesc
            {
                Texture = _texture,
                Range = new(0, 1, 0, 1),
                BeforeState = TextureState.Undefined,
                AfterState = TextureState.CopyDestination,
                Before = default,
                After = write,
            });
            commands.CopyBufferToTexture(
                new() { Buffer = upload.SliceElements(0, upload.Count), BytesPerRow = pitch, RowsPerImage = height },
                new() { Texture = _texture, Width = width, Height = height });
            commands.Barrier(new TextureBarrierDesc
            {
                Texture = _texture,
                Range = new(0, 1, 0, 1),
                BeforeState = TextureState.CopyDestination,
                AfterState = TextureState.Sampled,
                Before = write,
                After = new(PipelineStage.FragmentShader, ResourceAccess.ShaderRead),
            });
            commands.Finish();
            using IGraphicsSubmission submission = device.Queue.Submit([commands]);
            await submission.WaitAsync();
            _sampler = device.CreateSampler(new() { MinFilter = filter, MagFilter = filter, MipmapFilter = filter, AddressU = AddressMode.ClampToEdge, AddressV = AddressMode.ClampToEdge });
            _view = _texture.CreateView();
        }
        catch
        {
            Dispose();
            throw;
        }
    }
}
