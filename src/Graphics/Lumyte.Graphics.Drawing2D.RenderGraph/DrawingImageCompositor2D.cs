using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Composites GPU-resident premultiplied images over rectangular pixel regions.</summary>
public sealed class DrawingImageCompositor2D : IDisposable
{
    private static readonly BarrierScope _sample = new(PipelineStage.VertexShader | PipelineStage.FragmentShader, ResourceAccess.ShaderRead);
    private readonly IGraphicDevice _device;
    private readonly IGraphicsShader _vertex;
    private readonly IGraphicsShader _fragment;
    private readonly IGraphicsPipeline _pipeline;

    /// <summary>Initializes a new instance of the <see cref="DrawingImageCompositor2D"/> class.</summary>
    /// <param name="device">The device borrowed through compositor retirement.</param>
    public DrawingImageCompositor2D(IGraphicDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        _device = device;
        _vertex = device.CreateShader(ShaderArtifact.LoadEmbedded(typeof(Renderer2D).Assembly, "Lumyte.Drawing2D.raster-cache-vertex.lshader"));
        try
        {
            _fragment = device.CreateShader(ShaderArtifact.LoadEmbedded(typeof(Renderer2D).Assembly, "Lumyte.Drawing2D.raster-cache-fragment.lshader"));
            try
            {
                _pipeline = device.CreateGraphicsPipeline(new() { VertexShader = _vertex, FragmentShader = _fragment });
            }
            catch
            {
                _fragment.Dispose();
                throw;
            }
        }
        catch
        {
            _vertex.Dispose();
            throw;
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _pipeline.Dispose();
        _fragment.Dispose();
        _vertex.Dispose();
    }

    /// <summary>Declares a rectangular, linearly filtered image composite in device pixels.</summary>
    /// <param name="builder">The receiving graph.</param>
    /// <param name="image">A borrowed, premultiplied single-level texture already in sampled state.</param>
    /// <param name="target">A borrowed render target.</param>
    /// <param name="destination">The source image's destination rectangle in target pixels.</param>
    /// <param name="clip">An axis-aligned clip in target pixels.</param>
    public void AppendTo(GraphicsPipelineBuilder builder, IGraphicsTexture image, DrawingTarget2D target, Rect2D destination, Rect2D clip)
    {
        ArgumentNullException.ThrowIfNull(image);
        AppendImagesCore(builder, target, [new(image, destination, clip)]);
    }

    /// <summary>Composites clipped, linearly filtered images in painter order. Only device binding limits split a batch.</summary>
    /// <param name="builder">The receiving graph.</param>
    /// <param name="target">The destination. A clear applies once, even when every placement is clipped out.</param>
    /// <param name="images">Placements in device pixels. Keep the sampled images alive and unchanged through GPU completion.</param>
    public void AppendImages(GraphicsPipelineBuilder builder, DrawingTarget2D target, ReadOnlyMemory<DrawingImagePlacement2D> images)
        => AppendImagesCore(builder, target, images.Span);

    /// <summary>Composites images under an additional axis-aligned parent clip in target pixels.</summary>
    /// <param name="builder">The receiving graph.</param>
    /// <param name="target">The destination.</param>
    /// <param name="images">Sampleable images in painter order.</param>
    /// <param name="parentClip">Intersection of inherited clips. Empty clips preserve the target load operation.</param>
    public void AppendImages(GraphicsPipelineBuilder builder, DrawingTarget2D target, ReadOnlyMemory<DrawingImagePlacement2D> images, Rect2D parentClip)
    {
        if (parentClip.Width < 0 || parentClip.Height < 0 || !float.IsFinite(parentClip.X) || !float.IsFinite(parentClip.Y)
            || !float.IsFinite(parentClip.X + parentClip.Width) || !float.IsFinite(parentClip.Y + parentClip.Height))
        {
            throw new ArgumentOutOfRangeException(nameof(parentClip));
        }

        AppendImagesCore(builder, target, images.Span, parentClip);
    }

    /// <summary>Composites the completed regions of a pixel-aligned image in one render pass.</summary>
    /// <param name="builder">The receiving graph.</param>
    /// <param name="image">The premultiplied image in sampled state, with the same extent as the target.</param>
    /// <param name="target">The render target to load and overlay.</param>
    /// <param name="regions">Non-overlapping pixel regions retained through GPU completion.</param>
    public void AppendCompletedRegions(GraphicsPipelineBuilder builder, IGraphicsTexture image, DrawingTarget2D target, ReadOnlyMemory<ScissorRect> regions)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(target);
        if (!ReferenceEquals(builder.Device, _device) || target.Description.Width != image.Width || target.Description.Height != image.Height || target.LoadOp != AttachmentLoadOp.Load)
        {
            throw new ArgumentException("Completed image regions require a same-device, pixel-aligned load target.", nameof(target));
        }

        foreach (ScissorRect region in regions.Span)
        {
            if (region.Width == 0 || region.Height == 0 || (ulong)region.X + region.Width > image.Width || (ulong)region.Y + region.Height > image.Height)
            {
                throw new ArgumentException("Completed regions must have positive extents inside the image.", nameof(regions));
            }
        }

        if (regions.IsEmpty)
        {
            return;
        }

        GraphicsPipelineTexture source = builder.GetOrImportTexture(image, TextureState.Sampled, _sample);
        Append(builder, _pipeline, source, target, new(0, 0, image.Width, image.Height), default, FilterMode.Nearest, regions);
    }

    internal static void Append(GraphicsPipelineBuilder builder, IGraphicsPipeline pipeline, GraphicsPipelineTexture source, DrawingTarget2D target, Rect2D placement, ScissorRect scissor, FilterMode filter, ReadOnlyMemory<ScissorRect> regions = default)
    {
        ImageDraw[] draws = [new(source, placement, scissor, regions)];
        AppendPass(builder, pipeline, target, filter, draws);
    }

    private static void AppendPass(GraphicsPipelineBuilder builder, IGraphicsPipeline pipeline, DrawingTarget2D target, FilterMode filter, ReadOnlyMemory<ImageDraw> draws)
    {
        if (draws.IsEmpty && target.LoadOp == AttachmentLoadOp.Load)
        {
            return;
        }

        GraphicsPipelineTexture destination = target.Image.Linked ?? builder.GetOrImportTexture(target.Image.Texture, target.Image.InitialState, target.Image.InitialScope);
        SamplerDesc sampler = new() { MinFilter = filter, MagFilter = filter, MipmapFilter = FilterMode.Nearest, AddressU = AddressMode.ClampToEdge, AddressV = AddressMode.ClampToEdge, LodMaxClamp = 0 };
        bool clear = target.LoadOp == AttachmentLoadOp.Clear;
        LRgba<float> color = target.ClearColor.ToLinear<float>().PremultiplyLinear<float>();
        GraphicsPipelinePass pass = builder.AddPass("drawing2d.raster-cache-composite", context =>
        {
            using GraphicsPipelineRenderEncoder render = context.BeginRenderPass(new() { ColorAttachments = [new() { Texture = destination, LoadOp = target.LoadOp, StoreOp = AttachmentStoreOp.Store, ClearValue = new(color.R, color.G, color.B, color.A) }] });
            if (draws.IsEmpty)
            {
                return;
            }

            render.SetPipeline(pipeline);
            render.SetRenderState(new()
            {
                Rasterization = new() { Cull = CullMode.None },
                ColorTargets = [new() { BlendEnable = true, Color = new() { Source = BlendFactor.One, Destination = BlendFactor.OneMinusSourceAlpha }, Alpha = new() { Source = BlendFactor.One, Destination = BlendFactor.OneMinusSourceAlpha } }],
            });
            render.SetViewport(new(0, 0, target.Description.Width, target.Description.Height, 0, 1));
            render.SetBlendConstant(default);
            render.SetStencilReference(0);
            IGpuRef<IGraphicsSampler> samplerRef = context.GetGpuRef(sampler);
            foreach (ImageDraw draw in draws.Span)
            {
                Rect2D placement = draw.Destination;
                var arguments = new RasterCacheArguments2D(context.GetGpuRef(draw.Source), samplerRef, new Vector2(placement.Width, placement.Height), new Vector2(placement.X, placement.Y));
                render.SetArguments(in arguments);
                if (draw.Regions.IsEmpty)
                {
                    render.SetScissor(draw.Scissor);
                    render.Draw(3);
                }
                else
                {
                    foreach (ScissorRect region in draw.Regions.Span)
                    {
                        render.SetScissor(region);
                        render.Draw(3);
                    }
                }
            }
        }).UseTexture(destination, TextureState.ColorAttachment, new(PipelineStage.ColorOutput, clear ? ResourceAccess.ColorWrite : ResourceAccess.ColorRead | ResourceAccess.ColorWrite), discard: clear);

        if (!draws.IsEmpty)
        {
            pass.UseSampler(sampler);
            HashSet<GraphicsPipelineTexture>? declared = draws.Length > 1 ? [] : null;
            foreach (ImageDraw draw in draws.Span)
            {
                if (declared is null || declared.Add(draw.Source))
                {
                    pass.UseTexture(draw.Source, new TextureViewDesc(), TextureState.Sampled, _sample);
                }
            }

            pass.AttachPreparedPayload(builder.CreatePreparedPayload());
        }
    }

    private static bool Valid(Rect2D rect) => float.IsFinite(rect.X) && float.IsFinite(rect.Y)
        && float.IsFinite(rect.X + rect.Width) && float.IsFinite(rect.Y + rect.Height) && rect.Width > 0 && rect.Height > 0;

    private static int Pixel(float value, uint size) => (int)Math.Clamp(MathF.Ceiling(value - 0.5f), 0, size);

    private static uint SourceCapacity(ArgumentTableBindingLimits limits)
    {
        // Every image in a pass is admitted to the same argument table, with one sampler and one color output.
        ulong fixedCost = (ulong)limits.ReservedBindings + limits.ColorAttachmentBindingWeight
            + ((ulong)Math.Max(1u, limits.MinimumSamplerBindings) * limits.SamplerBindingWeight);
        uint capacity = Math.Min(limits.TextureSlots, limits.TexturesPerDraw);
        if (limits.TextureBindingWeight != 0)
        {
            uint remaining = (uint)(limits.CombinedBindings - Math.Min(limits.CombinedBindings, fixedCost));
            capacity = Math.Min(capacity, remaining / limits.TextureBindingWeight);
        }

        return capacity;
    }

    private void AppendImagesCore(GraphicsPipelineBuilder builder, DrawingTarget2D target, ReadOnlySpan<DrawingImagePlacement2D> images, Rect2D? parentClip = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(target);
        if (!ReferenceEquals(builder.Device, _device))
        {
            throw new ArgumentException("The compositor and graph must belong to the same device.", nameof(builder));
        }

        var draws = new ImageDraw[images.Length];
        int count = 0;
        foreach ((IGraphicsTexture image, Rect2D destination, Rect2D clip) in images)
        {
            ArgumentNullException.ThrowIfNull(image);
            if (!Valid(destination) || !Valid(clip))
            {
                throw new ArgumentException("Image bounds must be finite pixel rectangles.", nameof(images));
            }

            int left = Pixel(Math.Max(destination.X, clip.X), target.Description.Width);
            int top = Pixel(Math.Max(destination.Y, clip.Y), target.Description.Height);
            int right = Pixel(Math.Min(destination.X + destination.Width, clip.X + clip.Width), target.Description.Width);
            int bottom = Pixel(Math.Min(destination.Y + destination.Height, clip.Y + clip.Height), target.Description.Height);
            if (parentClip is { } parent)
            {
                left = Math.Max(left, Pixel(parent.X, target.Description.Width));
                top = Math.Max(top, Pixel(parent.Y, target.Description.Height));
                right = Math.Min(right, Pixel(parent.X + parent.Width, target.Description.Width));
                bottom = Math.Min(bottom, Pixel(parent.Y + parent.Height, target.Description.Height));
            }

            if (left >= right || top >= bottom)
            {
                continue;
            }

            GraphicsPipelineTexture source = builder.GetOrImportTexture(image, TextureState.Sampled, _sample);
            draws[count++] = new(source, destination, new((uint)left, (uint)top, (uint)(right - left), (uint)(bottom - top)), default);
        }

        int start = 0;
        uint capacity = SourceCapacity(_device.Caps.ArgumentTableBindingLimits);
        if (count > capacity)
        {
            if (capacity == 0)
            {
                throw new NotSupportedException("The device cannot bind a sampled image for compositing.");
            }

            var sources = new HashSet<GraphicsPipelineTexture>();
            for (int index = 0; index < count; index++)
            {
                if (sources.Add(draws[index].Source) && sources.Count > capacity)
                {
                    AppendPass(builder, _pipeline, target, FilterMode.Linear, draws.AsMemory(start, index - start));
                    target = target with { LoadOp = AttachmentLoadOp.Load };
                    start = index;
                    sources.Clear();
                    sources.Add(draws[index].Source);
                }
            }
        }

        AppendPass(builder, _pipeline, target, FilterMode.Linear, draws.AsMemory(start, count - start));
    }

    private readonly record struct ImageDraw(GraphicsPipelineTexture Source, Rect2D Destination, ScissorRect Scissor, ReadOnlyMemory<ScissorRect> Regions);
}
