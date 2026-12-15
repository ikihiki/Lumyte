using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.ImageEffects;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Tests;

/// <summary>Exercises the public effect-like drawing facade and its isolated retained ownership.</summary>
public sealed partial class DrawingFacadeTests
{
    private static TextureDesc Description() => new() { Width = 8, Height = 8, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled };

    private static DrawList2D Commands(int frame)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(frame % 2, 0, 6, 8), new SRgba<float>(1, 0, 0, 1));
        return canvas.End();
    }

    private sealed class Facade(DrawingRenderer2D first, DrawingRenderer2D second, TextureDesc description, DrawingPipelineResources2D resources, Lifetime lifetime) : IGraphicsPipelineDefinition<(DrawList2D Commands, DrawingTarget2D Target)>
    {
        internal EffectImage? Image { get; private set; }

        public void AppendTo(GraphicsPipelineBuilder builder, (DrawList2D Commands, DrawingTarget2D Target) input, CancellationToken cancellationToken = default)
        {
            EffectImage a = builder.AppendDrawing(first, input.Commands, description, resources, cancellationToken: cancellationToken);
            EffectImage b = builder.AppendGaussianBlur(a, 3, 3);
            Image = a;
            builder.AppendDrawing(second, builder.AppendOpacity(b, 0.5f), input.Target, resources, cancellationToken: cancellationToken);
            builder.Retain(lifetime);
        }
    }

    private sealed class Lifetime : IGraphicsPipelineLifetime
    {
        internal int Failures { get; set; }

        internal int Attempts { get; private set; }

        public void Validate()
        {
        }

        public void Dispose()
        {
            Attempts++;
            if (Failures-- > 0)
            {
                throw new InvalidOperationException("injected cleanup");
            }
        }
    }
}
