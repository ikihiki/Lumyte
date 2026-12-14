using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

// Prepared scenes borrow the caller's target and never use these offscreen
// resources. Standalone rendering can also omit readback when timing draws.
internal sealed class DrawingCaptureTarget2D(IGraphicDevice device, TextureDesc description) : IDisposable
{
    private IGraphicsTexture? _output;
    private IGraphicsTextureView? _view;
    private IGraphicsBuffer<byte>? _readback;

    internal IGraphicsTexture Output => _output ??= device.CreateTexture(description with { Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource });

    internal IGraphicsTextureView View => _view ??= Output.CreateView();

    internal IGraphicsBuffer<byte> Readback => _readback ??= device.CreateBuffer<byte>(new() { Count = (ulong)Pitch * description.Height, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });

    internal uint Pitch { get; } = RowPitch(device, description);

    public void Dispose()
    {
        _readback?.Dispose();
        _view?.Dispose();
        _output?.Dispose();
    }

    private static uint RowPitch(IGraphicDevice device, TextureDesc description)
    {
        uint alignment = device.GetTextureCopyLayout(description.Format).BytesPerRowAlignment;
        return (((description.Width * 4) + alignment - 1) / alignment) * alignment;
    }
}
