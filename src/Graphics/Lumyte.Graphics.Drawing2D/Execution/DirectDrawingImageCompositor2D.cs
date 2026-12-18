using System.Numerics;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>Prepares direct, premultiplied image composition without a graph or pipeline session.</summary>
/// <remarks>Keep this compositor and borrowed images alive until all prepared commands have completed and been disposed.</remarks>
public sealed class DirectDrawingImageCompositor2D : IDisposable
{
    private readonly IGraphicDevice _device;
    private readonly IGraphicsShader _vertex;
    private readonly IGraphicsShader _fragment;
    private readonly IGraphicsPipeline _pipeline;
    private readonly IGraphicsSampler _sampler;

    /// <summary>Initializes a new instance of the <see cref="DirectDrawingImageCompositor2D"/> class.</summary>
    /// <param name="device">The borrowed device.</param>
    public DirectDrawingImageCompositor2D(IGraphicDevice device)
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
                try
                {
                    _sampler = device.CreateSampler(new() { MinFilter = FilterMode.Linear, MagFilter = FilterMode.Linear, MipmapFilter = FilterMode.Nearest, AddressU = AddressMode.ClampToEdge, AddressV = AddressMode.ClampToEdge, LodMaxClamp = 0 });
                }
                catch
                {
                    _pipeline.Dispose();
                    throw;
                }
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

    /// <summary>Prepares images in painter order, intersecting each clip with its parent and target extent.</summary>
    /// <param name="target">The device-pixel target; its load operation applies even when no images remain visible.</param>
    /// <param name="images">Borrowed single-level premultiplied images already in sampled state.</param>
    /// <param name="parentClip">The inherited device-pixel clip.</param>
    /// <returns>Resources to record once and dispose only after command disposal and confirmed completion or abandonment.</returns>
    public PreparedDraw2D Prepare(RenderTarget2D target, ReadOnlyMemory<DrawingImagePlacement2D> images, Rect2D parentClip)
    {
        ArgumentNullException.ThrowIfNull(target);
        Validate(parentClip, allowEmpty: true);
        var batches = new List<IPreparedCommandBatch2D>();
        try
        {
            foreach (DrawingImagePlacement2D image in images.Span)
            {
                ArgumentNullException.ThrowIfNull(image.Image);
                Validate(image.Destination, allowEmpty: false);
                Validate(image.Clip, allowEmpty: false);
                Rect2D destination = image.Destination;
                Rect2D clip = image.Clip;
                uint width = target.View.Texture.Width;
                uint height = target.View.Texture.Height;
                int left = Pixel(Math.Max(Math.Max(destination.X, clip.X), parentClip.X), width);
                int top = Pixel(Math.Max(Math.Max(destination.Y, clip.Y), parentClip.Y), height);
                int right = Pixel(Math.Min(Math.Min(destination.X + destination.Width, clip.X + clip.Width), parentClip.X + parentClip.Width), width);
                int bottom = Pixel(Math.Min(Math.Min(destination.Y + destination.Height, clip.Y + clip.Height), parentClip.Y + parentClip.Height), height);
                if (left < right && top < bottom)
                {
                    batches.Add(new Batch(this, image, new((uint)left, (uint)top, (uint)(right - left), (uint)(bottom - top))));
                }
            }

            return new(target, batches);
        }
        catch
        {
            foreach (IPreparedCommandBatch2D batch in batches)
            {
                batch.Dispose();
            }

            throw;
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _sampler.Dispose();
        _pipeline.Dispose();
        _fragment.Dispose();
        _vertex.Dispose();
    }

    private static int Pixel(float value, uint size) => (int)Math.Clamp(MathF.Ceiling(value - 0.5f), 0, size);

    private static void Validate(Rect2D rect, bool allowEmpty)
    {
        if (!float.IsFinite(rect.X) || !float.IsFinite(rect.Y) || !float.IsFinite(rect.Width) || !float.IsFinite(rect.Height)
            || !float.IsFinite(rect.X + rect.Width) || !float.IsFinite(rect.Y + rect.Height)
            || rect.Width < 0 || rect.Height < 0 || (!allowEmpty && (rect.Width == 0 || rect.Height == 0)))
        {
            throw new ArgumentOutOfRangeException(nameof(rect));
        }
    }

    private sealed class Batch : IPreparedCommandBatch2D
    {
        private readonly DirectDrawingImageCompositor2D _owner;
        private readonly IGraphicsTextureView _source;
        private readonly IArgumentTable _table;
        private readonly RasterCacheArguments2D _arguments;
        private readonly ScissorRect _clip;

        internal Batch(DirectDrawingImageCompositor2D owner, DrawingImagePlacement2D image, ScissorRect clip)
        {
            _owner = owner;
            _clip = clip;
            _source = image.Image.CreateView();
            try
            {
                _table = owner._device.CreateArgumentTable(new() { TextureCapacity = 1, SamplerCapacity = 1 });
                try
                {
                    _arguments = new(_table.WriteTexture(0, _source), _table.WriteSampler(0, owner._sampler), new Vector2(image.Destination.Width, image.Destination.Height), new Vector2(image.Destination.X, image.Destination.Y));
                }
                catch
                {
                    _table.Dispose();
                    throw;
                }
            }
            catch
            {
                _source.Dispose();
                throw;
            }
        }

        public void DeclareResources(IDrawingResourceDeclarations2D resources)
        {
            resources.UseTextureView(_source, new(PipelineStage.FragmentShader, ResourceAccess.ShaderRead));
            resources.UseSampler(_owner._sampler);
        }

        public void Record(IGraphicsCommandBuffer commands, IGraphicsTextureView target)
        {
            IRenderEncoder render = commands.BeginRenderPass(new() { ColorAttachments = [new() { View = target, LoadOp = AttachmentLoadOp.Load, StoreOp = AttachmentStoreOp.Store }] });
            try
            {
                render.SetPipeline(_owner._pipeline);
                render.SetArgumentTable(_table);
                render.SetRenderState(new()
                {
                    Rasterization = new() { Cull = CullMode.None },
                    ColorTargets = [new() { BlendEnable = true, Color = new() { Source = BlendFactor.One, Destination = BlendFactor.OneMinusSourceAlpha }, Alpha = new() { Source = BlendFactor.One, Destination = BlendFactor.OneMinusSourceAlpha } }],
                });
                render.SetViewport(new(0, 0, target.Texture.Width, target.Texture.Height, 0, 1));
                render.SetScissor(_clip);
                render.SetBlendConstant(default);
                render.SetStencilReference(0);
                render.SetArguments(in _arguments);
                render.Draw(3);
            }
            finally
            {
                render.End();
            }
        }

        public void Dispose()
        {
            _table.Dispose();
            _source.Dispose();
        }
    }
}
