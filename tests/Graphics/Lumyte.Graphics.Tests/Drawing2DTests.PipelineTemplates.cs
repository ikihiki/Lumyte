using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.ImageEffects;
using Lumyte.Graphics.Pipelines;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks detached builtin lowering through ordinary graphics-template invocation.</summary>
public sealed partial class Drawing2DTests
{
    private static readonly AsyncLocal<bool> _pipelineTemplateDrawing = new();
    private static readonly AsyncLocal<bool> _pipelineTemplateFixedComparison = new();

    /// <summary>Runs the independent geometry, correlated clips, paints, image and glyph oracles through template lowering.</summary>
    /// <returns>The software-Vulkan GPU checks.</returns>
    [Trait("Execution", "Gpu")]
    [GpuFact]
    public async Task VulkanPipelineTemplatesBuiltinFamiliesAsync()
    {
        using var device = VulkanDevice.Create();
        await CheckPipelineTemplateFamiliesAsync(device);
    }

    /// <summary>Runs the same independent oracles through WGSL template lowering.</summary>
    /// <returns>The wgpu GPU checks.</returns>
    [Trait("Execution", "Gpu")]
    [GpuFact]
    public async Task WgpuPipelineTemplatesBuiltinFamiliesAsync()
    {
        using var device = WgpuDevice.Create();
        await CheckPipelineTemplateFamiliesAsync(device);
    }

    /// <summary>Checks reusable drawing templates with fresh target, sampled input and native owner on Vulkan.</summary>
    /// <returns>The completed analytic readbacks.</returns>
    [Trait("Execution", "Gpu")]
    [GpuFact]
    public async Task VulkanDrawingPipelineTemplatesAsync()
    {
        using var device = VulkanDevice.Create();
        await CheckDrawingPipelineTemplatesAsync(device);
    }

    /// <summary>Checks the same template and painter ordering with WGSL single-instance fallback draws.</summary>
    /// <returns>The completed analytic readbacks.</returns>
    [Trait("Execution", "Gpu")]
    [GpuFact]
    public async Task WgpuDrawingPipelineTemplatesAsync()
    {
        using var device = WgpuDevice.Create();
        await CheckDrawingPipelineTemplatesAsync(device);
    }

    /// <summary>Checks declared layer opacity, deferred parent clipping and backdrop replacement through Vulkan templates.</summary>
    /// <returns>The completed layer readbacks.</returns>
    [Trait("Execution", "Gpu")]
    [GpuFact]
    public async Task VulkanLayerPipelineTemplatesAsync()
    {
        using var device = VulkanDevice.Create();
        await CheckLayerPipelineTemplatesAsync(device);
    }

    /// <summary>Checks identical layer and backdrop declarations through wgpu templates.</summary>
    /// <returns>The completed layer readbacks.</returns>
    [Trait("Execution", "Gpu")]
    [GpuFact]
    public async Task WgpuLayerPipelineTemplatesAsync()
    {
        using var device = WgpuDevice.Create();
        await CheckLayerPipelineTemplatesAsync(device);
    }

    private static async Task CheckPipelineTemplateFamiliesAsync(IGraphicDevice device)
    {
        _pipelineTemplateDrawing.Value = true;
        try
        {
            await CheckGeometryAsync(device);
            await CheckClipsAsync(device);
            await CheckGradientsAsync(device);
            await CheckCompositesAsync(device);
            await CheckPaintOpacityAsync(device);
            await CheckImagesAsync(device);
            await CheckGlyphRepresentationsAsync(device);
            _pipelineTemplateFixedComparison.Value = true;
            await CheckFixedRecordsAsync(device);
        }
        finally
        {
            _pipelineTemplateDrawing.Value = false;
            _pipelineTemplateFixedComparison.Value = false;
        }
    }

    private static async Task<Vector4[]> RenderTemplateSceneAsync(IGraphicDevice device, int width, int height, Action<RenderGraphCanvas2D> draw, IGraphicsTexture[]? inputs, float pixelScale)
    {
        var canvas = new RenderGraphCanvas2D();
        canvas.Begin();
        draw(canvas);
        RenderGraphDrawList2D list = canvas.End();
        var description = new TextureDesc { Width = (uint)width, Height = (uint)height, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled | TextureUsage.CopySource };
        var discovered = new List<IGraphicsTextureView>();
        using var template = DrawingPipelineTemplate2D.Compile(list, new() { Description = description, PixelScale = pixelScale, LoadOp = AttachmentLoadOp.Clear }, device.Caps, inputDiscovered: (slot, view) =>
        {
            Assert.Equal(discovered.Count, slot);
            discovered.Add(view);
        });
        using var resources = new DrawingPipelineResources2D(device);
        using var graph = new GraphicsPipelineBuilder(device);
        var imported = new Dictionary<IGraphicsTexture, GraphicsPipelineTexture>(ReferenceEqualityComparer.Instance);
        foreach (IGraphicsTexture input in inputs ?? [])
        {
            imported.Add(input, graph.ImportTexture(input, TextureState.Sampled, _sampleRead));
        }

        GraphicsPipelineTexture target = graph.CreateTexture(description);
        var bindings = new Dictionary<GraphicsTemplateTexture, GraphicsPipelineTexture> { [template.Target] = target };
        for (int slot = 0; slot < template.Textures.Count; slot++)
        {
            bindings.Add(template.Textures[slot], imported[discovered[slot].Texture]);
        }

        graph.Invoke(template.Template, bindings, new GraphicsTemplateArguments().Set(template.Resources, resources).Set(template.EffectShaders!, null));
        TextureCopyLayout layout = device.GetTextureCopyLayout(description.Format);
        uint pitch = ((((uint)width * 8) + layout.BytesPerRowAlignment - 1) / layout.BytesPerRowAlignment) * layout.BytesPerRowAlignment;
        uint byteCount = pitch * (uint)height;
        GraphicsPipelineBuffer<byte> result = graph.CreateBuffer<byte>(new() { Count = byteCount, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        graph.AddPass("readback", context => context.Commands.CopyTextureToBuffer(
            new() { Texture = context.GetTexture(target), Width = (uint)width, Height = (uint)height },
            new() { Buffer = context.GetBuffer(result).SliceElements(0, byteCount), BytesPerRow = pitch, RowsPerImage = (uint)height }))
            .UseTexture(target, TextureState.CopySource, _copyRead).UseBuffer(result, _copyWrite);
        graph.ExportBuffer(result, new(PipelineStage.Host, ResourceAccess.HostRead));
        using CompiledGraphicsPipeline plan = graph.Compile();
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        await plan.RecordAsync(commands);
        commands.Finish();
        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
        await submission.WaitAsync();
        IGraphicsBuffer<byte> readback = plan.GetBuffer(result);
        await readback.MapAsync();
        byte[] bytes = new byte[byteCount];
        readback.CopyTo(bytes);
        readback.Unmap();
        var pixels = new Vector4[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int offset = checked((int)((y * pitch) + (x * 8)));
                pixels[(y * width) + x] = new(ReadHalf(bytes, offset), ReadHalf(bytes, offset + 2), ReadHalf(bytes, offset + 4), ReadHalf(bytes, offset + 6));
            }
        }

        return pixels;
    }

    private static async Task CheckLayerPipelineTemplatesAsync(IGraphicDevice device)
    {
        var description = new TextureDesc { Width = 8, Height = 4, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled | TextureUsage.CopySource };
        var canvas = new RenderGraphCanvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 8, 4), _blue);
        canvas.Save();
        canvas.ClipRect(new(2, 0, 2, 4));
        canvas.BeginLayer(new() { ContentBounds = new(0, 0, 4, 4), PipelineEffects = ImageEffectPipeline.Create(new OpacityEffect(0.5f)), Opacity = 0.5f });
        canvas.FillRect(new(0, 0, 4, 4), _red);
        canvas.EndLayer();
        canvas.Restore();
        canvas.DrawBackdropEffect(new() { OutputBounds = new(6, 0, 2, 4), PipelineEffects = ImageEffectPipeline.Create(new OpacityEffect(0.5f)) });
        using var template = DrawingPipelineTemplate2D.Compile(canvas.End(), new() { Description = description, LoadOp = AttachmentLoadOp.Clear }, device.Caps);
        for (int frame = 0; frame < 2; frame++)
        {
            using var resources = new DrawingPipelineResources2D(device);
            using var graph = new GraphicsPipelineBuilder(device);
            GraphicsPipelineTexture target = graph.CreateTexture(description);
            graph.Invoke(template.Template, new Dictionary<GraphicsTemplateTexture, GraphicsPipelineTexture> { [template.Target] = target }, new GraphicsTemplateArguments().Set(template.Resources, resources).Set(template.EffectShaders!, null));
            TextureCopyLayout layout = device.GetTextureCopyLayout(description.Format);
            uint pitch = ((64 + layout.BytesPerRowAlignment - 1) / layout.BytesPerRowAlignment) * layout.BytesPerRowAlignment;
            uint byteCount = pitch * 4;
            GraphicsPipelineBuffer<byte> result = graph.CreateBuffer<byte>(new() { Count = byteCount, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
            graph.AddPass("readback", context => context.Commands.CopyTextureToBuffer(
                new() { Texture = context.GetTexture(target), Width = 8, Height = 4 },
                new() { Buffer = context.GetBuffer(result).SliceElements(0, byteCount), BytesPerRow = pitch, RowsPerImage = 4 }))
                .UseTexture(target, TextureState.CopySource, _copyRead).UseBuffer(result, _copyWrite);
            graph.ExportBuffer(result, new(PipelineStage.Host, ResourceAccess.HostRead));
            using CompiledGraphicsPipeline plan = graph.Compile();
            using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
            await plan.RecordAsync(commands);
            commands.Finish();
            using IGraphicsSubmission submission = device.Queue.Submit([commands]);
            await submission.WaitAsync();
            IGraphicsBuffer<byte> readback = plan.GetBuffer(result);
            await readback.MapAsync();
            byte[] bytes = new byte[byteCount];
            readback.CopyTo(bytes);
            readback.Unmap();
            Vector4 Pixel(int x) => new(ReadHalf(bytes, x * 8), ReadHalf(bytes, (x * 8) + 2), ReadHalf(bytes, (x * 8) + 4), ReadHalf(bytes, (x * 8) + 6));
            Assert.InRange(Vector4.Distance(new(0, 0, 1, 1), Pixel(0)), 0, 0.003f);
            Assert.InRange(Vector4.Distance(new(0.25f, 0, 0.75f, 1), Pixel(2)), 0, 0.003f);
            Assert.InRange(Vector4.Distance(new(0, 0, 0.5f, 0.5f), Pixel(7)), 0, 0.003f);
        }
    }

    private static async Task CheckDrawingPipelineTemplatesAsync(IGraphicDevice device)
    {
        var inputDescription = new TextureDesc { Width = 1, Height = 1, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.Sampled | TextureUsage.CopyDestination };
        var targetDescription = new TextureDesc { Width = 8, Height = 4, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
        DrawingPipelineAnalysis2D analysis;
        using (IGraphicsTexture source = device.CreateTexture(inputDescription))
        using (IGraphicsTextureView view = source.CreateView())
        using (IGraphicsSampler sampler = device.CreateSampler(new()))
        {
            var canvas = new Canvas2D();
            canvas.Begin();
            canvas.FillRect(new(0, 0, 8, 4), new SRgba<float>(1, 0, 0, 0.5f));
            canvas.Save();
            canvas.ClipRect(new(0, 0, 4, 4));
            canvas.FillCircle(new(2, 2), 100, new SRgba<float>(0, 0, 1, 0.5f));
            canvas.Restore();
            canvas.DrawImage(new(view, sampler), new(0, 0, 1, 1), new(6, 0, 2, 4));
            analysis = DrawingPipelineAnalysis2D.Analyze(canvas.End(), new() { Description = targetDescription, LoadOp = AttachmentLoadOp.Clear }, device.Caps);
        }

        Assert.Single(analysis.Textures);
        using var template = DrawingPipelineTemplate2D.Compile(analysis);
        for (int frame = 0; frame < 2; frame++)
        {
            using IGraphicsTexture input = device.CreateTexture(inputDescription);
            await UploadAsync(device, input, frame == 0 ? [0, 255, 0, 255] : [0, 0, 255, 255]);
            using var resources = new DrawingPipelineResources2D(device);
            using var graph = new GraphicsPipelineBuilder(device);
            GraphicsPipelineTexture target = graph.CreateTexture(targetDescription);
            GraphicsPipelineTexture sampled = graph.ImportTexture(input, TextureState.Sampled, _sampleRead);
            graph.Invoke(template.Template, new Dictionary<GraphicsTemplateTexture, GraphicsPipelineTexture> { [template.Target] = target, [template.Textures[0]] = sampled }, new GraphicsTemplateArguments().Set(template.Resources, resources));
            TextureCopyLayout layout = device.GetTextureCopyLayout(targetDescription.Format);
            uint pitch = ((64 + layout.BytesPerRowAlignment - 1) / layout.BytesPerRowAlignment) * layout.BytesPerRowAlignment;
            uint byteCount = pitch * 4;
            GraphicsPipelineBuffer<byte> result = graph.CreateBuffer<byte>(new() { Count = byteCount, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
            graph.AddPass("readback", context => context.Commands.CopyTextureToBuffer(
                new() { Texture = context.GetTexture(target), Width = 8, Height = 4 },
                new() { Buffer = context.GetBuffer(result).SliceElements(0, byteCount), BytesPerRow = pitch, RowsPerImage = 4 }))
                .UseTexture(target, TextureState.CopySource, _copyRead).UseBuffer(result, _copyWrite);
            graph.ExportBuffer(result, new(PipelineStage.Host, ResourceAccess.HostRead));
            using CompiledGraphicsPipeline plan = graph.Compile();
            using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
            await plan.RecordAsync(commands);
            resources.Dispose();
            commands.Finish();
            using IGraphicsSubmission submission = device.Queue.Submit([commands]);
            await submission.WaitAsync();
            IGraphicsBuffer<byte> readback = plan.GetBuffer(result);
            await readback.MapAsync();
            byte[] bytes = new byte[byteCount];
            readback.CopyTo(bytes);
            readback.Unmap();
            Vector4 Pixel(int x) => new(ReadHalf(bytes, x * 8), ReadHalf(bytes, (x * 8) + 2), ReadHalf(bytes, (x * 8) + 4), ReadHalf(bytes, (x * 8) + 6));
            Assert.InRange(Vector4.Distance(new(0.25f, 0, 0.5f, 0.75f), Pixel(1)), 0, 0.003f);
            Assert.InRange(Vector4.Distance(new(0.5f, 0, 0, 0.5f), Pixel(5)), 0, 0.003f);
            Assert.InRange(Vector4.Distance(frame == 0 ? new(0, 1, 0, 1) : new(0, 0, 1, 1), Pixel(7)), 0, 0.003f);
        }
    }
}
