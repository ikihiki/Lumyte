using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.ImageEffects;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks revision-driven stable node pages through the public common pipeline path.</summary>
public sealed partial class RetainedPipelineUploadTests
{
    private static TextureDesc Description() => new() { Width = 64, Height = 4, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled };

    private static DrawingTarget2D Target(IGraphicsTexture texture, TextureDesc description) => new() { Description = description, Image = new(texture, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear };

    private static DrawList2D Content(int node, int count, bool blue = false)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        for (int index = 0; index < count; index++)
        {
            canvas.FillRect(new(node * 8, 0, 8, 4), new SRgba<float>(blue ? 0 : 1, 0, blue ? 1 : 0, 1));
        }

        return canvas.End();
    }

    private static async Task FrameAsync(GraphicsPipelineSession session, Definition definition, DrawingScene2D scene, DrawingTarget2D target)
    {
        using DrawingSceneReadLease2D lease = scene.Borrow();
        await session.ExecuteAsync(definition, (lease, target));
    }

    private sealed class Effects(DrawingRenderer2D first, DrawingRenderer2D second, DrawingPipelineResources2D resources, TextureDesc description, Lifetime lifetime) : IGraphicsPipelineDefinition<(DrawingSceneReadLease2D Scene, DrawingTarget2D Target)>
    {
        public void AppendTo(GraphicsPipelineBuilder builder, (DrawingSceneReadLease2D Scene, DrawingTarget2D Target) input, CancellationToken cancellationToken = default)
        {
            builder.Retain(lifetime);
            EffectImage image = builder.AppendDrawing(first, input.Scene, description, resources, cancellationToken);
            EffectImage blur = builder.AppendGaussianBlur(image, 3, 3);
            builder.AppendDrawing(second, builder.AppendOpacity(blur, 0.5f), input.Target, resources, cancellationToken: cancellationToken);
        }
    }

    private sealed class Culling(DrawingRenderer2D first, DrawingRenderer2D second, DrawingPipelineResources2D resources, TextureDesc description) : IGraphicsPipelineDefinition<(DrawingSceneReadLease2D Scene, DrawingTarget2D Target)>
    {
        internal bool Consume { get; set; }

        public void AppendTo(GraphicsPipelineBuilder builder, (DrawingSceneReadLease2D Scene, DrawingTarget2D Target) input, CancellationToken cancellationToken = default)
        {
            EffectImage image = builder.AppendDrawing(first, input.Scene, description, resources, cancellationToken);
            if (Consume)
            {
                builder.AppendDrawing(second, image, input.Target, resources, cancellationToken: cancellationToken);
            }
            else
            {
                builder.AddPass("keep-recording", _ => { }).KeepAlive();
            }
        }
    }

    private sealed class Lifetime : IGraphicsPipelineLifetime
    {
        internal int Failures { get; set; }

        public void Validate()
        {
        }

        public void Dispose()
        {
            if (Failures-- > 0)
            {
                throw new InvalidOperationException("injected retained cleanup");
            }
        }
    }

    private sealed class Definition(DrawingRenderer2D renderer, DrawingPipelineResources2D resources, bool repeat = false) : IGraphicsPipelineDefinition<(DrawingSceneReadLease2D Scene, DrawingTarget2D Target)>
    {
        public void AppendTo(GraphicsPipelineBuilder builder, (DrawingSceneReadLease2D Scene, DrawingTarget2D Target) input, CancellationToken cancellationToken = default)
        {
            renderer.AppendTo(builder, input.Scene, input.Target, resources, cancellationToken);
            if (repeat)
            {
                renderer.AppendTo(builder, input.Scene, input.Target, resources, cancellationToken);
            }
        }
    }
}
