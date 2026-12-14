using Ahjo.Wgpu.Native;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Wgpu;

internal sealed unsafe partial class WgpuCommandBuffer
{
    private WGPUCommandEncoderImpl* _encoder;
    private WGPUCommandBufferImpl* _command;
    private WgpuGpuTimings? _timings;

    internal WGPUCommandBufferImpl* Native => _command;

    internal void EndRender(WgpuRenderEncoder pass, WGPURenderPassEncoderImpl* handle)
    {
        ValidateEnd(pass);
        WGPU.wgpuRenderPassEncoderEnd(handle);
        pass.ReleaseNative();
        _active = null;
    }

    internal void EndCompute(WgpuComputeEncoder pass, WGPUComputePassEncoderImpl* handle)
    {
        ValidateEnd(pass);
        WGPU.wgpuComputePassEncoderEnd(handle);
        pass.ReleaseNative();
        _active = null;
    }

    internal bool TryReportGpuTimings() => _timings?.TryReport() ?? true;

    private static WGPUTexelCopyTextureInfo TextureInfo(TextureCopyRegion region) => new()
    {
        texture = ((WgpuTexture)region.Texture).Native.Handle,
        mipLevel = region.MipLevel,
        origin = new() { x = region.OriginX, y = region.OriginY, z = region.BaseArrayLayer },
        aspect = WGPUTextureAspect.All,
    };

    private static WGPUExtent3D Extent(TextureCopyRegion region) => new() { width = region.Width, height = region.Height, depthOrArrayLayers = region.ArrayLayerCount };

    private void Initialize()
    {
        _encoder = WGPU.wgpuDeviceCreateCommandEncoder(_owner.NativeDevice.Handle, null);
        if (_encoder == null)
        {
            throw new InvalidOperationException("WebGPU command encoder creation failed.");
        }

        if (WgpuGpuTimings.CapturePath is { Length: > 0 } path)
        {
            try
            {
                _timings = new(_owner, path);
            }
            catch
            {
                WGPU.wgpuCommandEncoderRelease(_encoder);
                _encoder = null;
                throw;
            }
        }
    }

    private void CopyBufferNative<TSource, TDestination>(WgpuBuffer<TSource> source, ulong sourceOffset, WgpuBuffer<TDestination> destination, ulong destinationOffset, ulong size)
        where TSource : unmanaged
        where TDestination : unmanaged
        => WGPU.wgpuCommandEncoderCopyBufferToBuffer(_encoder, source.Native.Handle, sourceOffset, destination.Native.Handle, destinationOffset, size);

    private void CopyTextureNative(TextureCopyRegion source, TextureCopyRegion destination)
    {
        WGPUTexelCopyTextureInfo src = TextureInfo(source);
        WGPUTexelCopyTextureInfo dst = TextureInfo(destination);
        WGPUExtent3D size = Extent(source);
        WGPU.wgpuCommandEncoderCopyTextureToTexture(_encoder, &src, &dst, &size);
    }

    private void CopyBufferTextureNative(BufferTextureCopyLayout buffer, TextureCopyRegion region, bool upload)
    {
        var bytes = new WGPUTexelCopyBufferInfo
        {
            buffer = ((WgpuBuffer<byte>)buffer.Buffer.Buffer).Native.Handle,
            layout = new() { offset = buffer.Buffer.OffsetInBytes, bytesPerRow = buffer.BytesPerRow, rowsPerImage = buffer.RowsPerImage },
        };
        WGPUTexelCopyTextureInfo texture = TextureInfo(region);
        WGPUExtent3D size = Extent(region);
        if (upload)
        {
            WGPU.wgpuCommandEncoderCopyBufferToTexture(_encoder, &bytes, &texture, &size);
        }
        else
        {
            WGPU.wgpuCommandEncoderCopyTextureToBuffer(_encoder, &texture, &bytes, &size);
        }
    }

    private void MemoryBarrierNative(MemoryBarrierDesc barrier)
    {
        // WebGPU provides visibility and transitions for ordered resource usages.
    }

    private void BufferBarrierNative<T>(WgpuBuffer<T> buffer, BufferBarrierDesc<T> barrier)
        where T : unmanaged
    {
        // WebGPU provides visibility for ordered buffer usages.
    }

    private void TextureBarrierNative(WgpuTexture texture, TextureBarrierDesc barrier)
    {
        // WebGPU owns physical image transitions.
    }

    private IRenderEncoder BeginRenderNative(RenderColorAttachmentDesc[] attachments, RenderDepthStencilAttachmentDesc? depth)
    {
        Span<WGPURenderPassColorAttachment> colors = stackalloc WGPURenderPassColorAttachment[attachments.Length];
        for (int i = 0; i < attachments.Length; i++)
        {
            RenderColorAttachmentDesc a = attachments[i];
            colors[i] = new()
            {
                view = ((WgpuTextureView)a.View).Native.Handle,
                depthSlice = uint.MaxValue,
                loadOp = a.LoadOp == AttachmentLoadOp.Clear ? WGPULoadOp.Clear : WGPULoadOp.Load,
                storeOp = a.StoreOp == AttachmentStoreOp.Store ? WGPUStoreOp.Store : WGPUStoreOp.Discard,
                clearValue = new() { r = a.ClearValue.Red, g = a.ClearValue.Green, b = a.ClearValue.Blue, a = a.ClearValue.Alpha },
            };
        }

        WGPURenderPassDepthStencilAttachment depthAttachment = default;
        if (depth != null)
        {
            bool stencil = depth.View.Info.Format == TextureFormat.Depth24Stencil8;
            depthAttachment = new()
            {
                view = ((WgpuTextureView)depth.View).Native.Handle,
                depthLoadOp = depth.DepthLoadOp == AttachmentLoadOp.Clear ? WGPULoadOp.Clear : WGPULoadOp.Load,
                depthStoreOp = depth.DepthStoreOp == AttachmentStoreOp.Store ? WGPUStoreOp.Store : WGPUStoreOp.Discard,
                depthClearValue = depth.DepthClearValue,
                stencilLoadOp = stencil ? (depth.StencilLoadOp == AttachmentLoadOp.Clear ? WGPULoadOp.Clear : WGPULoadOp.Load) : WGPULoadOp.Undefined,
                stencilStoreOp = stencil ? (depth.StencilStoreOp == AttachmentStoreOp.Store ? WGPUStoreOp.Store : WGPUStoreOp.Discard) : WGPUStoreOp.Undefined,
                stencilClearValue = depth.StencilClearValue,
            };
        }

        fixed (WGPURenderPassColorAttachment* data = colors)
        {
            var desc = new WGPURenderPassDescriptor { colorAttachmentCount = (nuint)colors.Length, colorAttachments = data, depthStencilAttachment = depth == null ? null : &depthAttachment };
            WGPUPassTimestampWrites timestamps = default;
            if (_timings is not null)
            {
                TextureViewInfo info = (attachments.Length > 0 ? attachments[0].View : depth!.View).Info;
                IGraphicsTexture texture = (attachments.Length > 0 ? attachments[0].View : depth!.View).Texture;
                timestamps = _timings.BeginPass(Math.Max(1u, texture.Width >> (int)info.BaseMipLevel), Math.Max(1u, texture.Height >> (int)info.BaseMipLevel));
                desc.timestampWrites = &timestamps;
            }

            WGPURenderPassEncoderImpl* pass = WGPU.wgpuCommandEncoderBeginRenderPass(_encoder, &desc);
            if (pass == null)
            {
                throw new InvalidOperationException("WebGPU render pass creation failed.");
            }

            return new WgpuRenderEncoder(this, pass, attachments, depth);
        }
    }

    private IComputeEncoder BeginComputeNative()
    {
        WGPUComputePassDescriptor descriptor = default;
        WGPUPassTimestampWrites timestamps = default;
        if (_timings is not null)
        {
            timestamps = _timings.BeginPass(0, 0, compute: true);
            descriptor.timestampWrites = &timestamps;
        }

        WGPUComputePassEncoderImpl* pass = WGPU.wgpuCommandEncoderBeginComputePass(_encoder, &descriptor);
        if (pass == null)
        {
            throw new InvalidOperationException("WebGPU compute pass creation failed.");
        }

        return new WgpuComputeEncoder(this, pass);
    }

    private void FinishNative()
    {
        _timings?.Resolve(_encoder);
        _command = WGPU.wgpuCommandEncoderFinish(_encoder, null);
        if (_command == null)
        {
            State = CommandBufferState.Faulted;
            throw new InvalidOperationException("WebGPU command finalization failed.");
        }

        WGPU.wgpuCommandEncoderRelease(_encoder);
        _encoder = null;
    }

    private void DiscardActivePassNative()
    {
        // Retirement permits releasing an unfinished pass without recording End on a lost device.
        switch (_active)
        {
            case WgpuRenderEncoder render:
                render.ReleaseNative();
                break;
            case WgpuComputeEncoder compute:
                compute.ReleaseNative();
                break;
        }

        _active = null;
    }

    private void DisposeNative()
    {
        _timings?.Dispose();
        _timings = null;
        if (_encoder != null)
        {
            WGPU.wgpuCommandEncoderRelease(_encoder);
        }

        if (_command != null)
        {
            WGPU.wgpuCommandBufferRelease(_command);
        }
    }
}
