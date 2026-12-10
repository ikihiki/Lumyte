using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks page admission budgets remain page-local in ordinary typed drawing components.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Checks several individually admissible pages do not become one oversized registration operation.</summary>
    /// <param name="images">Whether textures and samplers also force separate pages.</param>
    /// <returns>The completed managed recording without native rasterization claims.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TypedPipelineReferenceBudgetsArePageLocalAsync(bool images)
    {
        using var native = new CpuGraphicsDevice();
        ArgumentTableBindingLimits limits = native.Caps.ArgumentTableBindingLimits with
        {
            BufferSlots = images ? 5u : 2u,
            BuffersPerDraw = images ? 5u : 2u,
            TextureSlots = 1,
            TexturesPerDraw = 1,
            SamplerSlots = 1,
            SamplersPerDraw = 1,
            CombinedBindings = images ? 7u : 2u,
            MaximumBufferRangeBytes = images ? 4096ul : 256ul,
        };
        var device = new PartitionDevice(native, native.Caps with { ArgumentTableBindingLimits = limits, MaxStorageBufferBindingSize = images ? 4096ul : 256ul });
        var description = new TextureDesc { Width = 12, Height = 4, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled };
        using IGraphicsTexture target = device.CreateTexture(description);
        using IGraphicsSampler sampler = device.CreateSampler(DrawingProgramLayout.Nearest);
        var sources = new List<IGraphicsTexture>();
        var views = new List<IGraphicsTextureView>();
        try
        {
            var canvas = new Canvas2D();
            canvas.Begin();
            for (int index = 0; index < 12; index++)
            {
                if (images)
                {
                    IGraphicsTexture image = device.CreateTexture(new() { Width = 1, Height = 1, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.Sampled });
                    sources.Add(image);
                    IGraphicsTextureView view = image.CreateView();
                    views.Add(view);
                    canvas.DrawImage(new(view, sampler), new(0, 0, 1, 1), new(index, 0, 1, 4));
                }
                else
                {
                    canvas.FillRect(new(index, 0, 1, 4), new SRgba<float>(1, 0, 0, 1));
                }
            }

            DrawList2D commands = canvas.End();
            DrawingRecordCompilation2D compiled = DrawingRecordCompiler2D.Compile(commands, new() { Description = description, LoadOp = AttachmentLoadOp.Clear }, device.Caps);
            Assert.True(compiled.Pages.Length > 1);
            await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
            using DrawingRenderer2D renderer = new StandardDrawingPipelineBuilder2D().Build(session);
            using var resources = new DrawingPipelineResources2D(device);
            using GraphicsPipelineBuilder execution = session.CreateBuilder();
            renderer.AppendTo(execution, commands, new() { Description = description, Image = new(target, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear }, resources);
            using CompiledGraphicsPipeline plan = execution.Compile();
            using IGraphicsCommandBuffer recording = device.CreateCommandBuffer(new());
            await plan.RecordAsync(recording);
            Assert.Equal(12, native.DrawnInstances);
            Assert.NotEmpty(device.Tables);
            Assert.All(device.Tables, item =>
            {
                Assert.InRange(item.Desc.BufferCapacity, 0u, limits.BuffersPerDraw);
                Assert.InRange(item.Desc.TextureCapacity, 0u, limits.TexturesPerDraw);
                Assert.InRange(item.Desc.SamplerCapacity, 0u, limits.SamplersPerDraw);
                Assert.True((ulong)item.Desc.BufferCapacity + item.Desc.TextureCapacity + item.Desc.SamplerCapacity <= limits.CombinedBindings);
            });
            recording.Dispose();
        }
        finally
        {
            foreach (IGraphicsTextureView view in views)
            {
                view.Dispose();
            }

            foreach (IGraphicsTexture image in sources)
            {
                image.Dispose();
            }
        }
    }
}
