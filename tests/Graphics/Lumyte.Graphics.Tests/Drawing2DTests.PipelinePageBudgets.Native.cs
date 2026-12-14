using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.ImageEffects;
using Lumyte.Graphics.Pipelines;
using Lumyte.Graphics.Validation;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks page-local registrations and ordered pixels using real native backends.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Checks strict page budgets on real Vulkan, including layers and custom components.</summary>
    /// <returns>The completed native pixel verification.</returns>
    [Trait("Execution", "Gpu")]
    [GpuFact]
    public async Task VulkanTypedPipelinePageBudgetsAsync()
    {
        using var raw = VulkanDevice.Create();
        using var native = new ValidationDevice(raw);
        await CheckTypedPipelinePageBudgetsAsync(native);
    }

    /// <summary>Checks strict page budgets on real Wgpu, including layers and custom components.</summary>
    /// <returns>The completed native pixel verification.</returns>
    [Trait("Execution", "Gpu")]
    [GpuFact]
    public async Task WgpuTypedPipelinePageBudgetsAsync()
    {
        using var raw = WgpuDevice.Create();
        using var native = new ValidationDevice(raw);
        await CheckTypedPipelinePageBudgetsAsync(native);
    }

    private static async Task CheckTypedPipelinePageBudgetsAsync(IGraphicDevice native)
    {
        foreach (bool images in new[] { false, true })
        {
            ArgumentTableBindingLimits admitted = native.Caps.ArgumentTableBindingLimits;
            uint buffers = images ? 5u : 2u;
            uint combined = checked(admitted.ReservedBindings + (2 * admitted.TextureBindingWeight) + admitted.SamplerBindingWeight + (buffers * admitted.BufferBindingWeight) + admitted.ColorAttachmentBindingWeight);
            Assert.True(admitted.BufferSlots >= buffers && admitted.BuffersPerDraw >= buffers && admitted.TextureSlots >= 2 && admitted.TexturesPerDraw >= 2 && admitted.SamplerSlots >= 1 && admitted.SamplersPerDraw >= 1 && admitted.CombinedBindings >= combined);
            ArgumentTableBindingLimits limits = admitted with { BufferSlots = buffers, BuffersPerDraw = buffers, TextureSlots = 2, TexturesPerDraw = 2, SamplerSlots = 1, SamplersPerDraw = 1, CombinedBindings = combined, MaximumBufferRangeBytes = images ? 4096ul : 256ul };
            var device = new PartitionDevice(native, native.Caps with { ArgumentTableBindingLimits = limits, MaxStorageBufferBindingSize = images ? 4096ul : 256ul });
            using var resources = new DrawingPipelineResources2D(device);
            using IGraphicsSampler nearest = device.CreateSampler(DrawingProgramLayout.Nearest);
            using IGraphicsSampler linear = device.CreateSampler(DrawingProgramLayout.Nearest with { MinFilter = FilterMode.Linear, MagFilter = FilterMode.Linear });
            var textures = new List<IGraphicsTexture>();
            var views = new List<IGraphicsTextureView>();
            try
            {
                if (images)
                {
                    for (int index = 0; index < 10; index++)
                    {
                        IGraphicsTexture image = device.CreateTexture(new() { Width = 1, Height = 1, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.Sampled | TextureUsage.CopyDestination });
                        textures.Add(image);
                        await UploadAsync(device, image, index % 2 == 0 ? [255, 0, 0, 255] : [0, 0, 255, 255]);
                        views.Add(image.CreateView());
                    }
                }

                foreach (bool custom in new[] { false, true })
                {
                    foreach (bool layered in new[] { false, true })
                    {
                        if (!images && layered)
                        {
                            continue;
                        }

                        var canvas = new RenderGraphCanvas2D();
                        canvas.Begin();
                        if (layered)
                        {
                            canvas.FillRect(new(0, 0, 10, 4), new SRgba<float>(0, 1, 0, 0.25f));
                            canvas.BeginLayer(new() { ContentBounds = new(0, 0, 10, 4), PipelineEffects = ImageEffectPipeline.Create(new OpacityEffect(0.5f)) });
                        }

                        for (int index = 0; index < 10; index++)
                        {
                            if (images)
                            {
                                canvas.DrawImage(new(views[index], index % 2 == 0 ? nearest : linear), new(0, 0, 1, 1), new(index, 0, 1, 4));
                            }
                            else
                            {
                                canvas.FillRect(new(index, 0, 1, 4), index % 2 == 0 ? _red : _blue);
                            }
                        }

                        if (layered)
                        {
                            canvas.EndLayer();
                        }

                        RenderGraphDrawList2D list = canvas.End();
                        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
                        using DrawingRenderer2D renderer = custom
                            ? new DrawingPipelineBuilder2D().SelectCommand(command => command is FillRectCommand2D or DrawImageCommand2D, ExplicitPageComponents).Build(session)
                            : new StandardDrawingPipelineBuilder2D().Build(session);
                        var description = new TextureDesc { Width = 10, Height = 4, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled | TextureUsage.CopySource };
                        using IGraphicsTexture target = device.CreateTexture(description);
                        uint pitch = PartitionPitch(device);
                        using IGraphicsBuffer<byte> readback = device.CreateBuffer<byte>(new() { Count = pitch * 4, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
                        using GraphicsPipelineBuilder graph = session.CreateBuilder();
                        GraphicsPipelineTexture linked = graph.ImportTexture(target, TextureState.Undefined, default);
                        GraphicsPipelineBuffer<byte> output = graph.ImportBuffer(readback, default);
                        renderer.AppendTo(graph, list, new() { Description = description, Image = new(target, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear }, resources);
                        graph.AddPass("readback", context => PartitionCopy(context.Commands, context.GetTexture(linked), context.GetBuffer(output), pitch)).UseTexture(linked, TextureState.CopySource, _copyRead).UseBuffer(output, _copyWrite);
                        graph.ExportBuffer(output, new(PipelineStage.Host, ResourceAccess.HostRead));
                        using CompiledGraphicsPipeline plan = graph.Compile();
                        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
                        await plan.RecordAsync(commands);
                        commands.Finish();
                        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
                        await submission.WaitAsync();
                        await AssertPartitionPixelsAsync(readback, pitch, layered);
                        Assert.All(device.Tables, item =>
                        {
                            Assert.InRange(item.Desc.BufferCapacity, 0u, limits.BuffersPerDraw);
                            Assert.InRange(item.Desc.TextureCapacity, 0u, limits.TexturesPerDraw);
                            Assert.InRange(item.Desc.SamplerCapacity, 0u, limits.SamplersPerDraw);
                        });
                        device.Tables.Clear();
                    }
                }
            }
            finally
            {
                foreach (IGraphicsTextureView view in views)
                {
                    view.Dispose();
                }

                foreach (IGraphicsTexture texture in textures)
                {
                    texture.Dispose();
                }
            }
        }
    }

    private static GraphicsValue<DrawOutput> ExplicitPageComponents(GraphicsPipelineTemplateBuilder builder, GraphicsValue<DrawInput> input)
    {
        GraphicsResourceValue<IGraphicsTexture> target = DrawingStages.Target(input);
        GraphicsValue<PreparedDraw> prepared = builder.SubPipeline("custom-prepare", input, child =>
        {
            GraphicsValue<GeometryDraw> geometry = child.Stage("geometry", child.Input, DrawingStages.BuildGeometry);
            GraphicsValue<ReferencedDraw> references = child.Stage("references", geometry, DrawingStages.ResolveReferences);
            return child.StageAsync("pack", references, DrawingStages.PrepareUploadAsync);
        });
        return builder.SubPipeline("custom-record", prepared, child =>
        {
            GraphicsValue<TransferredDraw> transferred = child.Stage("transfer", child.Input, DrawingStages.Transfer);
            return child.Stage("draw", transferred, DrawingStages.Draw2D(target));
        });
    }
}
