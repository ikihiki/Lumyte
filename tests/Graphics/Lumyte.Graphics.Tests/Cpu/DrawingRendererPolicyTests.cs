using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks command-independent renderer policy and fresh typed admissions.</summary>
public sealed partial class DrawingRendererPolicyTests
{
    /// <summary>Checks one policy accepts different recordings and freezes builder configuration.</summary>
    /// <returns>The completed independent runs.</returns>
    [Fact]
    public async Task RendererAcceptsChangingCommandsAsync()
    {
        using var device = new CpuGraphicsDevice();
        int selected = 0;
        DrawingPipelineBuilder2D builder = new DrawingPipelineBuilder2D().SelectCommand(command => command is FillRectCommand2D, (author, input) =>
        {
            selected++;
            return DrawingPipelineBuilder2D.Standard(author, input);
        });
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D renderer = builder.Build(session);
        builder.Select(_ => true, (_, _, _) => throw new InvalidOperationException("Not in frozen policy."));
        for (int frame = 0; frame < 2; frame++)
        {
            var canvas = new Canvas2D();
            canvas.Begin();
            if (frame == 0)
            {
                canvas.FillRect(new(0, 0, 4, 4), new SRgba<float>(1, 0, 0, 1));
            }
            else
            {
                canvas.FillCircle(new(2, 2), 1, new SRgba<float>(0, 1, 0, 1));
            }

            DrawList2D list = canvas.End();
            var description = new TextureDesc { Width = 4, Height = 4, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled };
            using IGraphicsTexture texture = device.CreateTexture(description);
            using var resources = new DrawingPipelineResources2D(device);
            using GraphicsPipelineBuilder execution = session.CreateBuilder();
            renderer.AppendTo(execution, list, new() { Description = description, Image = new(texture, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear }, resources);
            using CompiledGraphicsPipeline plan = execution.Compile();
            using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
            await plan.RecordAsync(commands);
            commands.Dispose();
        }

        Assert.Equal(1, selected);
        Assert.True(device.Counters.Draws >= 2);
        Assert.False(typeof(DrawingRenderer2D).Assembly.GetType("Lumyte.Graphics.Drawing2D.RenderGraph.DrawingPipelineTemplate2D")!.IsPublic);
        Assert.False(typeof(DrawingRenderer2D).Assembly.GetType("Lumyte.Graphics.Drawing2D.RenderGraph.DrawingFrameInput2D")!.IsPublic);
    }

    /// <summary>Checks whole-recording optimizers inspect every command and close only future admissions.</summary>
    /// <returns>The completed already-admitted run.</returns>
    [Fact]
    public async Task WholeRecordingComposerSeesCommandsBeforeRendererClosesAsync()
    {
        using var device = new CpuGraphicsDevice();
        int inspected = 0;
        DrawingPipelineBuilder2D builder = new DrawingPipelineBuilder2D().Select(_ => true, (author, input, commands) =>
        {
            inspected = commands.Count;
            Assert.All(commands, command => Assert.IsType<FillRectCommand2D>(command));
            GraphicsResourceValue<IGraphicsTexture> target = DrawingStages.Target(input);
            return author.SubPipeline("whole-recording", input, child =>
            {
                GraphicsValue<GeometryDraw> geometry = child.Stage("geometry", child.Input, DrawingStages.BuildGeometry);
                GraphicsValue<ReferencedDraw> refs = child.Stage("references", geometry, DrawingStages.ResolveReferences);
                GraphicsValue<PreparedDraw> packed = child.StageAsync("pack", refs, DrawingStages.PrepareUploadAsync);
                GraphicsValue<TransferredDraw> transferred = child.Stage("transfer", packed, DrawingStages.Transfer);
                return child.Stage("draw", transferred, DrawingStages.Draw2D(target));
            });
        });
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D renderer = builder.Build(session);
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 2, 2), new SRgba<float>(1, 0, 0, 1));
        canvas.FillRect(new(2, 0, 2, 2), new SRgba<float>(0, 1, 0, 1));
        DrawList2D list = canvas.End();
        var description = new TextureDesc { Width = 4, Height = 4, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled };
        using IGraphicsTexture texture = device.CreateTexture(description);
        using var resources = new DrawingPipelineResources2D(device);
        using GraphicsPipelineBuilder execution = session.CreateBuilder();
        var target = new DrawingTarget2D { Description = description, Image = new(texture, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear };
        renderer.AppendTo(execution, list, target, resources);
        renderer.Dispose();
        Assert.Throws<ObjectDisposedException>(() => renderer.AppendTo(execution, list, target, resources));
        Assert.Equal(2, inspected);
        using CompiledGraphicsPipeline plan = execution.Compile();
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        await plan.RecordAsync(commands);
        Assert.True(device.Counters.Draws > 0);
        commands.Dispose();
    }
}
