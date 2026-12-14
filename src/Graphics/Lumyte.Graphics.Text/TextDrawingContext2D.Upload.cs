using System.Diagnostics;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Text;

/// <summary>Transfers complete and partial Unicode blocks through one reusable staging buffer.</summary>
public sealed partial class TextDrawingContext2D
{
    private readonly List<UploadRegion> _uploads = [];
    private IGraphicsBuffer<byte>? _upload;
    private IGraphicsCommandBuffer? _uploadCommands;
    private IGraphicsSubmission? _uploadSubmission;
    private long _uploadSubmissions;
    private long _uploadCopies;

    private static ulong Align(ulong value, ulong alignment) => checked((value + alignment - 1) / alignment * alignment);

    private async ValueTask UploadReadyAsync(CancellationToken token)
    {
        if (_uploadSubmission is not null)
        {
            // A previous wait failed. Its resources cannot be rewritten before completion.
            await CompleteUploadAsync().ConfigureAwait(false);
            return;
        }

        if (_staged.Count == 0)
        {
            return;
        }

        _uploads.Clear();
        ulong length;
        try
        {
            length = PlanUploads(token);
        }
        finally
        {
            // Placement can reject a block even if planning is later cancelled.
            _staged.RemoveAll(static asset => asset.Failed);
        }

        if (length == 0)
        {
            return;
        }

        long recordStart = Stopwatch.GetTimestamp();
        if (_upload is null || length > _upload.Count)
        {
            _upload?.Dispose();
            _upload = null;
            _upload = _device.CreateBuffer<byte>(new() { Count = length, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload });
        }

        await _upload.MapAsync(token).ConfigureAwait(false);
        try
        {
            foreach (UploadRegion region in _uploads)
            {
                region.Write(_upload);
            }
        }
        finally
        {
            _upload.Unmap();
        }

        token.ThrowIfCancellationRequested();
        IGraphicsCommandBuffer commands = _device.CreateCommandBuffer(new() { Label = "text.atlas-upload" });
        try
        {
            commands.Barrier(new BufferBarrierDesc<byte> { Buffer = _upload.SliceElements(0, length), Before = new(PipelineStage.Host | PipelineStage.Copy, ResourceAccess.HostWrite | ResourceAccess.CopyRead), After = new(PipelineStage.Copy, ResourceAccess.CopyRead) });
            var pages = new HashSet<Page>();
            var read = new BarrierScope(PipelineStage.VertexShader | PipelineStage.FragmentShader, ResourceAccess.ShaderRead);
            var write = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyWrite);
            foreach (UploadRegion region in _uploads)
            {
                Page page = region.Asset.Page!;
                bool first = pages.Add(page);
                TextureState initial = page.Initialized ? TextureState.Sampled : TextureState.Undefined;
                commands.Barrier(new TextureBarrierDesc { Texture = page.Texture, Range = new(0, 1, 0, 1), BeforeState = first ? initial : TextureState.CopyDestination, AfterState = TextureState.CopyDestination, Before = first ? page.Initialized ? read : default : write, After = write });
                commands.CopyBufferToTexture(
                    new() { Buffer = _upload.SliceElements(region.Offset, region.Length), BytesPerRow = region.Pitch, RowsPerImage = (uint)region.Height },
                    new() { Texture = page.Texture, OriginX = (uint)(region.Asset.OriginX + region.X), OriginY = (uint)(region.Asset.OriginY + region.Y), Width = (uint)region.Width, Height = (uint)region.Height });
            }

            foreach (Page page in pages)
            {
                commands.Barrier(new TextureBarrierDesc { Texture = page.Texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.CopyDestination, AfterState = TextureState.Sampled, Before = write, After = read });
            }

            commands.Finish();
            token.ThrowIfCancellationRequested();
            long submitStart = Stopwatch.GetTimestamp();
            _uploadRecordTicks += submitStart - recordStart;
            _uploadSubmission = _device.Queue.Submit([commands]);
            _uploadSubmitTicks += Stopwatch.GetTimestamp() - submitStart;
            _uploadCommands = commands;
        }
        catch
        {
            commands.Dispose();
            throw;
        }

        await CompleteUploadAsync().ConfigureAwait(false);
    }

    private ulong PlanUploads(CancellationToken token)
    {
        int remaining = _options.MaxUploadBytesPerFrame;
        ulong length = 0;
        foreach (Asset asset in _staged)
        {
            if (asset.Image is not { } image || asset.Ready || asset.Failed)
            {
                continue;
            }

            token.ThrowIfCancellationRequested();
            int texelBytes = image.TexelBytes;

            // Defer an intact block that fits the next submission. Larger
            // blocks and partially uploaded rows still make bounded progress.
            if (remaining < texelBytes ||
                (length != 0 && asset.Cursor == 0 && image.Pixels.Length > remaining && image.Pixels.Length <= _options.MaxUploadBytesPerFrame))
            {
                break;
            }

            TextureCopyLayout layout = _device.GetTextureCopyLayout(image.Format);
            ulong offset = Align(length, layout.BufferOffsetAlignmentInBytes);
            int x = asset.Cursor % image.Width, y = asset.Cursor / image.Width;
            int width = Math.Min(image.Width - x, remaining / texelBytes);
            int height = x == 0 && width == image.Width ? Math.Min(image.Height - y, remaining / (width * texelBytes)) : 1;
            uint pitch = checked((uint)Align((ulong)(width * texelBytes), layout.BytesPerRowAlignment));
            ulong limit = Math.Min(_device.Caps.MaxBufferSize, int.MaxValue);
            if (offset > limit || pitch > limit - offset)
            {
                if (length != 0)
                {
                    break;
                }

                throw new NotSupportedException("A text atlas row exceeds the device upload size.");
            }

            height = (int)Math.Min((ulong)height, (limit - offset) / pitch);
            if (asset.Page is null && !TryPlaceBlock(asset, image))
            {
                asset.Failed = true;
                _cpuBytes -= asset.Bytes;
                asset.Bytes = 256;
                _cpuBytes += asset.Bytes;
                image.ReleaseUploadPixels();
                continue;
            }

            var region = new UploadRegion(asset, offset, pitch, x, y, width, height, texelBytes);
            _uploads.Add(region);
            length = offset + region.Length;
            remaining -= region.TexelBytes * region.Width * region.Height;
        }

        return length;
    }

    private bool TryPlaceBlock(Asset asset, UnicodeTextAtlasBlock2D image)
    {
        foreach (Page existing in _pages)
        {
            if (existing.Texture.Format == image.Format && existing.TryPlace(asset, image))
            {
                return true;
            }
        }

        uint maximum = _device.Caps.MaxTextureDimension2D;
        long available = _options.MaxGpuBytes - _gpuBytes;
        long blockBytes = (long)image.Width * image.Height * image.TexelBytes;
        if (image.Width > maximum || image.Height > maximum || blockBytes > available)
        {
            return false;
        }

        // Start small. Use integral block counts to avoid unusable strips on uniform text.
        int edge = (int)Math.Min((uint)_options.AtlasPageSize, maximum);
        if (_pages.Count == 0)
        {
            edge = Math.Min(edge, 512);
        }

        int columns = 1, rows = 1;
        if (image.Width <= edge && image.Height <= edge)
        {
            long capacity = Math.Max(1, available / blockBytes / 2);
            columns = (int)Math.Min(edge / image.Width, capacity);
            rows = (int)Math.Min(edge / image.Height, capacity / columns);
        }

        var page = new Page(_device, columns * image.Width, rows * image.Height, image.Format, _atlasSampler);
        _pages.Add(page);
        _gpuBytes += blockBytes * rows * columns;
        return page.TryPlace(asset, image);
    }

    private async ValueTask CompleteUploadAsync()
    {
        if (_uploadSubmission is not { } submission)
        {
            return;
        }

        long waitStart = Stopwatch.GetTimestamp();
        await submission.WaitAsync().ConfigureAwait(false);
        _uploadWaitTicks += Stopwatch.GetTimestamp() - waitStart;
        _uploadCommands!.Dispose();
        _uploadCommands = null;
        submission.Dispose();
        _uploadSubmission = null;
        _uploadSubmissions++;
        _uploadCopies += _uploads.Count;
        foreach (UploadRegion region in _uploads)
        {
            Asset asset = region.Asset;
            UnicodeTextAtlasBlock2D image = asset.Image!;
            asset.Page!.Initialized = true;
            asset.Cursor += region.Width * region.Height;
            _uploaded += region.Width * region.Height * region.TexelBytes;
            asset.Ready = asset.Cursor == image.Width * image.Height;
            if (asset.Ready)
            {
                _cpuBytes -= asset.Bytes;
                asset.Bytes = 256 + (image.Cells.Count * 64L);
                _cpuBytes += asset.Bytes;
                image.ReleaseUploadPixels();
                _residentGlyphs += image.GlyphCount;
                if (asset.IsCoverage)
                {
                    _coverageBlocks++;
                }

                Revision++;
            }
        }

        _staged.RemoveAll(static asset => asset.Ready);
        _uploads.Clear();
    }

    private readonly record struct UploadRegion(Asset Asset, ulong Offset, uint Pitch, int X, int Y, int Width, int Height, int TexelBytes)
    {
        internal ulong Length => Pitch * (ulong)Height;

        internal void Write(IGraphicsBuffer<byte> upload)
        {
            UnicodeTextAtlasBlock2D image = Asset.Image!;
            int rowBytes = Width * TexelBytes;
            int first = ((Y * image.Width) + X) * TexelBytes;
            if (Pitch == rowBytes && Width == image.Width)
            {
                upload.CopyBytesFrom(image.Pixels.Span.Slice(first, rowBytes * Height), Offset, Length);
                return;
            }

            for (int row = 0; row < Height; row++)
            {
                ReadOnlySpan<byte> pixels = image.Pixels.Span.Slice(first + (row * image.Width * TexelBytes), rowBytes);
                upload.CopyBytesFrom(pixels, Offset + ((ulong)row * Pitch), (ulong)rowBytes);
            }
        }
    }
}
