using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks page expansion preserves culling and retryable ownership on cancellation.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Checks unused page groups never acquire services, allocate GPU resources or materialize tables.</summary>
    /// <returns>The completed culled recording.</returns>
    [Fact]
    public async Task CulledPageGroupsDoNotPrepareAsync()
    {
        using var native = new CpuGraphicsDevice();
        PartitionDevice device = PageBudgetManagedDevice(native);
        var description = new TextureDesc { Width = 12, Height = 4, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled };
        using var resources = new DrawingPipelineResources2D(device);
        using var template = DrawingPipelineTemplate2D.Compile(PageBudgetSolidCommands(), new() { Description = description, LoadOp = AttachmentLoadOp.Clear }, device.Caps);
        using var graph = new GraphicsPipelineBuilder(device);
        GraphicsPipelineTexture target = graph.CreateTexture(description);
        graph.Invoke(template.Template, new DrawingFrameInput2D(target, [], resources), GraphicsOutputSelection.None);
        using CompiledGraphicsPipeline plan = graph.Compile();
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        await plan.RecordAsync(commands);
        Assert.Empty(device.Tables);
        Assert.Equal(0, native.Counters.BufferCreates);
        Assert.Equal(0, native.Counters.TextureCreates);
        Assert.Equal(0, native.Counters.ShaderCreates);
        Assert.Equal(0, native.Counters.Draws);
        commands.Dispose();
    }

    /// <summary>Checks completed page preparation cannot transfer/draw after cancellation and retains failed cleanup.</summary>
    /// <returns>The completed exact retry check.</returns>
    [Fact]
    public async Task PagePreparationCancellationRetainsRetryableOwnersAsync()
    {
        using var native = new CpuGraphicsDevice();
        PartitionDevice device = PageBudgetManagedDevice(native);
        var description = new TextureDesc { Width = 12, Height = 4, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled };
        using var resources = new DrawingPipelineResources2D(device);
        using var cancellation = new CancellationTokenSource();
        var owner = new PageBudgetOwner();
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsValue<DrawInput> input = author.Input(DrawingStages.InputStage(PageBudgetSolidCommands(), new() { Description = description, LoadOp = AttachmentLoadOp.Clear }, device.Caps));
        GraphicsValue<GeometryDraw> geometry = author.Stage("geometry", input, DrawingStages.BuildGeometry);
        GraphicsValue<ReferencedDraw> refs = author.Stage("references", geometry, DrawingStages.ResolveReferences);
        GraphicsValue<PreparedDraw> packed = author.StageAsync("pack", refs, DrawingStages.PrepareUploadAsync);
        var contract = new GraphicsStageContract<PreparedDraw, PreparedDraw>(packed.Shape, packed.Shape, packed.Shape.Fields.OfType<GraphicsResourceField>().Select(field => new GraphicsResourceOrigin(field, GraphicsResourceSource.Field(field))).ToArray(), [], GraphicsStageEffects.None);
        GraphicsValue<PreparedDraw> canceled = author.Stage("cancel-after-pack", packed, new GraphicsCpuStage<PreparedDraw, PreparedDraw>(contract, (context, value) =>
        {
            context.Own(owner);
            cancellation.Cancel();
            return value;
        }));
        GraphicsValue<TransferredDraw> transferred = author.Stage("transfer", canceled, DrawingStages.Transfer);
        GraphicsValue<DrawOutput> output = author.Stage("draw", transferred, DrawingStages.Draw2D(DrawingStages.Target(input)));
        using GraphicsPipelineTemplate<DrawingFrameInput2D, DrawOutput> template = author.Compile<DrawingFrameInput2D, DrawOutput>(output);
        using var graph = new GraphicsPipelineBuilder(device);
        GraphicsPipelineTexture target = graph.CreateTexture(description);
        graph.Invoke(template, new DrawingFrameInput2D(target, [], resources));
        CompiledGraphicsPipeline plan = graph.Compile();
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        Task recording = plan.RecordAsync(commands, cancellation.Token).AsTask();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => recording);
        Assert.True(recording.IsCanceled);
        Assert.True(native.Counters.BufferCreates > 0);
        Assert.Equal(0, native.Counters.Draws);
        Assert.Equal(0, native.Counters.Copies);
        Assert.Equal(0, owner.Attempts);
        commands.Dispose();
        Assert.Throws<InvalidOperationException>(plan.Dispose);
        Assert.Equal(1, owner.Attempts);
        Assert.False(owner.Returned);
        plan.Dispose();
        plan.Dispose();
        Assert.Equal(2, owner.Attempts);
        Assert.True(owner.Returned);
        resources.Dispose();
        Assert.Equal(0, native.Counters.LiveResources);
    }

    private static PartitionDevice PageBudgetManagedDevice(CpuGraphicsDevice native)
        => new(native, native.Caps with { MaxStorageBufferBindingSize = 256, ArgumentTableBindingLimits = native.Caps.ArgumentTableBindingLimits with { BufferSlots = 2, BuffersPerDraw = 2, CombinedBindings = 2, MaximumBufferRangeBytes = 256 } });

    private static DrawList2D PageBudgetSolidCommands()
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        for (int index = 0; index < 12; index++)
        {
            canvas.FillRect(new(index, 0, 1, 4), new SRgba<float>(1, 0, 0, 1));
        }

        return canvas.End();
    }

    private sealed class PageBudgetOwner : IDisposable
    {
        internal int Attempts { get; private set; }

        internal bool Returned { get; private set; }

        public void Dispose()
        {
            Attempts++;
            if (Attempts == 1)
            {
                throw new InvalidOperationException("retry page owner cleanup");
            }

            Returned = true;
        }
    }
}
