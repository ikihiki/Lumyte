using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks explicit typed acquisition, transfer ordering and failure retirement for drawing components.</summary>
public sealed class DrawingTypedStageIntegrationTests
{
    private static TextureDesc Description => new() { Width = 4, Height = 4, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled };

    /// <summary>Checks packing and initialized-transfer outputs cannot be interchanged in the public draw API.</summary>
    [Fact]
    public void PublicSurfaceRequiresDistinctTransferOutput()
    {
        Assert.Single(typeof(DrawOutput).GetConstructors());
        Assert.Equal(typeof(GraphicsResourceValue<IGraphicsTexture>), typeof(DrawOutput).GetProperty(nameof(DrawOutput.Target))!.PropertyType);
        Assert.IsType<GraphicsRecordingStageFactory<PreparedDraw, TransferredDraw>>(DrawingStages.Transfer);
        Assert.Equal(typeof(GraphicsRecordingStageFactory<TransferredDraw, DrawOutput>), typeof(DrawingStages).GetMethod(nameof(DrawingStages.Draw2D))!.ReturnType);
        Assert.Equal(typeof(GraphicsPipelineTemplate<DrawingFrameInput2D, DrawOutput>), typeof(DrawingPipelineTemplate2D).GetProperty(nameof(DrawingPipelineTemplate2D.Template))!.PropertyType);
        foreach (string name in new[] { "Target", "Textures", "Resources", "EffectShaders" })
        {
            Assert.Null(typeof(DrawingPipelineTemplate2D).GetProperty(name));
        }

        foreach (Type type in new[] { typeof(DrawInput), typeof(GeometryDraw), typeof(ReferencedDraw), typeof(PreparedDraw), typeof(TransferredDraw) })
        {
            Assert.Empty(type.GetConstructors());
            Assert.Empty(type.GetProperties());
        }
    }

    /// <summary>Rejects frame schema mismatch before any native work and preserves the receiving builder.</summary>
    /// <returns>The valid invocation after failed acquisition.</returns>
    [Fact]
    public async Task FrameCountMismatchDoesNotAllocateOrPoisonAdmissionAsync()
    {
        using var device = new CpuGraphicsDevice();
        using var resources = new DrawingPipelineResources2D(device);
        using var template = DrawingPipelineTemplate2D.Compile(List(), new() { Description = Description, LoadOp = AttachmentLoadOp.Clear }, device.Caps);
        using var execution = new GraphicsPipelineBuilder(device);
        GraphicsPipelineTexture target = execution.CreateTexture(Description);
        Assert.Throws<ArgumentException>(() => execution.Invoke(template.Template, new DrawingFrameInput2D(target, [target], resources)));
        Assert.Equal(0, device.Counters.TextureCreates);
        Assert.Equal(0, device.Counters.BufferCreates);
        Assert.Equal(0, device.Counters.ShaderCreates);
        execution.Invoke(template.Template, new DrawingFrameInput2D(target, [], resources));
        using CompiledGraphicsPipeline plan = execution.Compile();
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        await plan.RecordAsync(commands);
        Assert.True(device.Counters.Draws > 0);
        Assert.Equal(0, device.Counters.Submissions);
        commands.Dispose();
    }

    /// <summary>Drains an already-started CPU component before cancel/fault retirement; no transfer or draw can start.</summary>
    /// <param name="cancel">Whether the pending component cancels instead of faulting.</param>
    /// <returns>The completed failure-retirement checks.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailedPackingBoundaryPreventsTransferAndDrawAsync(bool cancel)
    {
        using var device = new CpuGraphicsDevice();
        using var resources = new DrawingPipelineResources2D(device);
        using var cancellation = new CancellationTokenSource();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var failure = new InvalidOperationException("drawing packing boundary");
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsValue<DrawInput> input = author.Input(DrawingStages.InputStage(List(), new() { Description = Description, LoadOp = AttachmentLoadOp.Clear }, device.Caps));
        GraphicsResourceValue<IGraphicsTexture> destination = DrawingStages.Target(input);
        GraphicsValue<GeometryDraw> geometry = author.Stage("geometry", input, DrawingStages.BuildGeometry);
        GraphicsValue<ReferencedDraw> referenced = author.Stage("references", geometry, DrawingStages.ResolveReferences);
        GraphicsResourceOrigin[] origins = referenced.Shape.Fields.OfType<GraphicsResourceField>().Select(field => new GraphicsResourceOrigin(field, GraphicsResourceSource.Field(field))).ToArray();
        var contract = new GraphicsStageContract<ReferencedDraw, ReferencedDraw>(referenced.Shape, referenced.Shape, origins, [], GraphicsStageEffects.None);
        GraphicsValue<ReferencedDraw> paused = author.StageAsync("pending-pack", referenced, new GraphicsAsyncCpuStage<ReferencedDraw, ReferencedDraw>(contract, async (_, value, token) =>
        {
            entered.SetResult();
            await pending.Task.ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            throw failure;
        }));
        GraphicsValue<PreparedDraw> prepared = author.StageAsync("pack", paused, DrawingStages.PrepareUploadAsync);
        GraphicsValue<TransferredDraw> transferred = author.Stage("transfer", prepared, DrawingStages.Transfer);
        GraphicsValue<DrawOutput> output = author.Stage("draw", transferred, DrawingStages.Draw2D(destination));
        using GraphicsPipelineTemplate<DrawingFrameInput2D, DrawOutput> template = author.Compile<DrawingFrameInput2D, DrawOutput>(output);
        using var execution = new GraphicsPipelineBuilder(device);
        GraphicsPipelineTexture target = execution.CreateTexture(Description);
        execution.Invoke(template, new DrawingFrameInput2D(target, [], resources));
        CompiledGraphicsPipeline plan = execution.Compile();
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        Task recording = plan.RecordAsync(commands, cancellation.Token).AsTask();
        await entered.Task;
        Assert.False(recording.IsCompleted);
        Assert.Throws<InvalidOperationException>(plan.Dispose);
        resources.Dispose();
        if (cancel)
        {
            cancellation.Cancel();
        }

        Assert.False(recording.IsCompleted);
        pending.SetResult();
        if (cancel)
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => recording);
        }
        else
        {
            Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => recording));
        }

        Assert.Equal(0, device.Counters.Draws);
        Assert.Equal(0, device.Counters.Submissions);
        commands.Dispose();
        plan.Dispose();
        plan.Dispose();
        Assert.Equal(0, device.Counters.LiveResources);
    }

    private static DrawList2D List()
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 4, 4), new SRgba<float>(1, 0, 0, 1));
        return canvas.End();
    }
}
