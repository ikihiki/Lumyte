using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.ImageEffects;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;
using Lumyte.Mathematics.Geometry;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Declares layered drawing and explicit image-effect pipelines in one reusable graphics definition.</summary>
public sealed partial class DrawingPipelineTemplate2D
{
    /// <summary>Analyzes layers, backdrop snapshots and declared image effects before authoring fixed graphics topology.</summary>
    /// <param name="list">The layered CPU recording, borrowed only during compilation.</param>
    /// <param name="target">The exact target geometry and attachment contract.</param>
    /// <param name="capabilities">The immutable device capability schema.</param>
    /// <param name="cancellationToken">Cancels definition analysis, never native recording.</param>
    /// <param name="inputDiscovered">Visits borrowed source views in output slot order during analysis only; never captured.</param>
    /// <returns>A single canonical definition; arbitrary callback effects reject before any declaration.</returns>
    public static DrawingPipelineTemplate2D Compile(RenderGraphDrawList2D list, DrawingTargetInfo2D target, DeviceCaps capabilities, CancellationToken cancellationToken = default, Action<int, IGraphicsTextureView>? inputDiscovered = null)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(capabilities);
        DrawingRecordCompiler2D.ValidateTarget(target);
        target = DrawingRecordCompiler2D.CopyGeometry(target);
        foreach (DrawingCommand2D command in list.Commands.Commands)
        {
            if (command is BeginLayerCommand2D { Options.Effects: not null } or DrawBackdropEffectCommand2D { Options.Effects: not null })
            {
                throw new NotSupportedException("Arbitrary graph callbacks are legacy-only; template mode requires PipelineEffects declarations.");
            }
        }

        var builder = new GraphicsPipelineTemplateBuilder();
        GraphicsTemplateTexture root = builder.InputTexture(target.Description, "drawing2d.target");
        GraphicsTemplateParameter<DrawingPipelineResources2D> resources = builder.Parameter<DrawingPipelineResources2D>();
        GraphicsTemplateParameter<ImageEffectShaders?> shaders = builder.Parameter<ImageEffectShaders?>();
        var external = new List<GraphicsTemplateTexture>();
        GraphicsTemplateTexture? fallback = null;
        GraphicsTemplateTexture Fallback()
        {
            if (fallback is not null)
            {
                return fallback;
            }

            fallback = builder.CreateTexture(new() { Width = 1, Height = 1, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled }, "drawing2d.fallback");
            Clear(fallback, new() { Description = fallback.Description, LoadOp = AttachmentLoadOp.Clear });
            return fallback;
        }

        void Clear(GraphicsTemplateTexture image, DrawingTargetInfo2D geometry)
        {
            if (geometry.LoadOp == AttachmentLoadOp.Load)
            {
                return;
            }

            builder.AddPass("drawing2d.initialize-target", context =>
            {
                LRgba<double> color = geometry.ClearColor.ToLinear<double>().PremultiplyLinear<double>();
                using GraphicsPipelineRenderEncoder encoder = context.Context.BeginRenderPass(new() { ColorAttachments = [new() { Texture = context.Texture(image), LoadOp = geometry.LoadOp, StoreOp = AttachmentStoreOp.Store, ClearValue = new(color.R, color.G, color.B, color.A) }] });
            }).UseTexture(image, TextureState.ColorAttachment, new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite), discard: true);
        }

        void Segment(DrawingCommand2D[] commands, GraphicsTemplateTexture image, DrawingTargetInfo2D geometry)
        {
            if (commands.Length == 0)
            {
                return;
            }

            int offset = external.Count;
            DrawingRecordCompilation2D analysis = DrawingRecordCompiler2D.Compile(new DrawList2D(commands), geometry with { LoadOp = AttachmentLoadOp.Load }, capabilities, cancellationToken, (slot, view) => inputDiscovered?.Invoke(offset + slot, view));
            GraphicsTemplateTexture[] sampled = analysis.Textures.Select(schema => builder.InputTexture(schema.Texture, $"drawing2d.input-{external.Count}")).ToArray();
            external.AddRange(sampled);
            DeclareCore(builder, analysis, image, sampled, resources);
        }

        (GraphicsTemplateTexture Image, DrawingTargetInfo2D Geometry) Intermediate(EffectPixelRect bounds)
        {
            var description = new TextureDesc { Width = (uint)bounds.Width, Height = (uint)bounds.Height, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled };
            GraphicsTemplateTexture image = builder.CreateTexture(description, "drawing2d.layer");
            var geometry = new DrawingTargetInfo2D { Description = description, PixelOrigin = new(bounds.X, bounds.Y), PixelScale = target.PixelScale, LoadOp = AttachmentLoadOp.Clear };
            Clear(image, geometry);
            return (image, geometry with { LoadOp = AttachmentLoadOp.Load });
        }

        EffectTemplateImage Apply(ImageEffectPipeline? effects, EffectTemplateImage source)
        {
            EffectTemplateImage output = effects is null ? source : effects.Declare(builder, [source], shaders);
            if (output.ColorSemantic != source.ColorSemantic)
            {
                throw new NotSupportedException("Drawing layers require display-linear output semantics.");
            }

            return output;
        }

        void Range(int begin, int end, GraphicsTemplateTexture destination, DrawingTargetInfo2D geometry)
        {
            IReadOnlyList<DrawingCommand2D> commands = list.Commands.Commands;
            int index = begin;
            while (index < end)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (commands[index] is BeginLayerCommand2D layer)
                {
                    int closing = LayerEnd(commands, index, end);
                    EffectPixelRect bounds = PixelBounds(layer.Options.ContentBounds, layer.State.Transform, geometry.PixelScale);
                    if (layer.Options.ContentBounds.Width != 0 && layer.Options.ContentBounds.Height != 0 && !bounds.IsEmpty)
                    {
                        (GraphicsTemplateTexture image, DrawingTargetInfo2D child) = Intermediate(bounds);
                        Range(index + 1, closing, image, child);
                        EffectTemplateImage effected = Apply(layer.Options.PipelineEffects, new(image, bounds, EffectColorSemantic.DisplayLinear));
                        if (layer.Options.Opacity != 1)
                        {
                            effected = ImageEffectPipeline.Create(new OpacityEffect(layer.Options.Opacity)).Declare(builder, [effected], shaders);
                        }

                        DrawingTemplateComposite2D.Declare(builder, destination, geometry, effected, WithClip(layer.State, layer.Options.OutputClip), Fallback(), resources);
                    }

                    index = closing + 1;
                }
                else if (commands[index] is DrawBackdropEffectCommand2D backdrop)
                {
                    if ((geometry.Description.Usage & TextureUsage.Sampled) == 0)
                    {
                        throw new ArgumentException("Backdrop effects require a Sampled destination.", nameof(target));
                    }

                    EffectPixelRect output = PixelBounds(backdrop.Options.OutputBounds, backdrop.State.Transform, geometry.PixelScale);
                    if (backdrop.Options.OutputBounds.Width != 0 && backdrop.Options.OutputBounds.Height != 0 && !output.IsEmpty)
                    {
                        var bounds = new EffectPixelRect((int)geometry.PixelOrigin.X, (int)geometry.PixelOrigin.Y, (int)geometry.Description.Width, (int)geometry.Description.Height);
                        (GraphicsTemplateTexture image, DrawingTargetInfo2D capture) = Intermediate(bounds);
                        var state = new DrawingState2D(Matrix3x2.Identity, ClipStack2D.Empty);
                        DrawingTemplateComposite2D.Declare(builder, image, capture, new(destination, bounds, EffectColorSemantic.DisplayLinear), state, Fallback(), resources, replace: true);
                        var original = new EffectTemplateImage(image, bounds, EffectColorSemantic.DisplayLinear);
                        EffectTemplateImage effected = Apply(backdrop.Options.PipelineEffects, original);
                        DrawingTemplateComposite2D.Declare(builder, destination, geometry, effected, WithClip(backdrop.State, backdrop.Options.OutputBounds), Fallback(), resources, original, replace: true);
                    }

                    index++;
                }
                else
                {
                    int first = index;
                    while (index < end && commands[index] is not (BeginLayerCommand2D or EndLayerCommand2D or DrawBackdropEffectCommand2D))
                    {
                        index++;
                    }

                    if (index == first)
                    {
                        throw new InvalidOperationException("Unexpected structural layer command.");
                    }

                    Segment(commands.Skip(first).Take(index - first).ToArray(), destination, geometry);
                }
            }
        }

        Clear(root, target);
        Range(0, list.Commands.Count, root, target with { LoadOp = AttachmentLoadOp.Load });
        builder.MarkOutput(root);
        return new(builder.Compile(), root, external.ToArray(), resources, shaders);
    }

    private static int LayerEnd(IReadOnlyList<DrawingCommand2D> commands, int begin, int end)
    {
        int depth = 1;
        for (int index = begin + 1; index < end; index++)
        {
            if (commands[index] is BeginLayerCommand2D)
            {
                depth++;
            }
            else if (commands[index] is EndLayerCommand2D && --depth == 0)
            {
                return index;
            }
        }

        throw new InvalidOperationException("Unclosed layer in recording.");
    }

    private static EffectPixelRect PixelBounds(Rect2D rectangle, Matrix3x2 transform, float scale)
    {
        Geometry2D.GetTransformedBoundsBcl(new(rectangle.X, rectangle.Y), new(rectangle.X + rectangle.Width, rectangle.Y + rectangle.Height), transform, scale, out Vector2 minimum, out Vector2 maximum);
        int x = checked((int)Math.Floor(minimum.X)), y = checked((int)Math.Floor(minimum.Y));
        return new(x, y, checked((int)Math.Ceiling(maximum.X) - x), checked((int)Math.Ceiling(maximum.Y) - y));
    }

    private static DrawingState2D WithClip(DrawingState2D state, Rect2D? rectangle)
    {
        if (rectangle is not Rect2D clip)
        {
            return state;
        }

        return state with { Clip = state.Clip.Add(new ClipElement2D(ModelValidation2D.RectanglePath(clip), state.Transform, FillRule2D.NonZero)) };
    }
}
