using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.ImageEffects;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Geometry;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Freezes layer structure and borrowed image schemas without retaining the source recording.</summary>
public static partial class DrawingStages
{
    /// <summary>Creates a typed input stage for frozen layer, backdrop and builtin drawing components.</summary>
    /// <param name="list">The source recording borrowed during compilation only.</param>
    /// <param name="target">The fixed target geometry.</param>
    /// <param name="capabilities">The immutable device capabilities.</param>
    /// <param name="cancellationToken">Cancellation before native preparation.</param>
    /// <param name="inputDiscovered">Visits borrowed source views in fixed schema order during compilation only.</param>
    /// <param name="select">Selects components for ordered command runs without crossing structural boundaries.</param>
    /// <returns>The contract-bearing unbound root input stage.</returns>
    internal static GraphicsInputStage<DrawingFrameInput2D, DrawInput> InputStage(RenderGraphDrawList2D list, DrawingTargetInfo2D target, DeviceCaps capabilities, CancellationToken cancellationToken = default, Action<int, IGraphicsTextureView>? inputDiscovered = null, Func<DrawingCommand2D, Func<GraphicsPipelineTemplateBuilder, GraphicsValue<DrawInput>, GraphicsValue<DrawOutput>>>? select = null)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(capabilities);
        DrawingRecordCompiler2D.ValidateTarget(target);
        if (list.HasCallbackEffects)
        {
            throw new NotSupportedException("Arbitrary callbacks require the explicit legacy adapter; reusable templates require PipelineEffects.");
        }

        target = DrawingRecordCompiler2D.CopyGeometry(target);
        var textures = new List<DrawingTextureSchema2D>();
        IReadOnlyList<DrawingCommand2D> commands = list.Commands.Commands;
        DrawingLayerNode[] Range(int begin, int end, DrawingTargetInfo2D geometry)
        {
            var nodes = new List<DrawingLayerNode>();
            int index = begin;
            while (index < end)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (commands[index] is BeginLayerCommand2D layer)
                {
                    if (layer.Options.BlendMode != CompositeMode2D.SrcOver && (geometry.Description.Usage & TextureUsage.Sampled) == 0)
                    {
                        throw new ArgumentException("Layer blending requires a Sampled parent target.", nameof(target));
                    }

                    int closing = LayerEnd(commands, index, end);
                    EffectPixelRect bounds = PixelBounds(layer.Options.ContentBounds, layer.State.Transform, geometry.PixelScale);
                    if (layer.Options.ContentBounds.Width != 0 && layer.Options.ContentBounds.Height != 0 && !bounds.IsEmpty)
                    {
                        DrawingTargetInfo2D child = IntermediateGeometry(bounds, geometry.PixelScale);
                        nodes.Add(new DrawingLayerNode.Layer(bounds, child, layer.State, layer.Options with { }, Range(index + 1, closing, child)));
                    }

                    index = closing + 1;
                }
                else if (commands[index] is DrawBackdropEffectCommand2D backdrop)
                {
                    if ((geometry.Description.Usage & TextureUsage.Sampled) == 0)
                    {
                        throw new ArgumentException("Backdrop effects require a Sampled destination.", nameof(target));
                    }

                    EffectPixelRect bounds = PixelBounds(backdrop.Options.OutputBounds, backdrop.State.Transform, geometry.PixelScale);
                    if (backdrop.Options.OutputBounds.Width != 0 && backdrop.Options.OutputBounds.Height != 0 && !bounds.IsEmpty)
                    {
                        nodes.Add(new DrawingLayerNode.Backdrop(backdrop.State, backdrop.Options with { }));
                    }

                    index++;
                }
                else
                {
                    int first = index;
                    Func<GraphicsPipelineTemplateBuilder, GraphicsValue<DrawInput>, GraphicsValue<DrawOutput>>? component = select?.Invoke(commands[first]);
                    while (index < end && commands[index] is not (BeginLayerCommand2D or EndLayerCommand2D or DrawBackdropEffectCommand2D))
                    {
                        if (index != first && select is not null && select(commands[index]) != component)
                        {
                            break;
                        }

                        index++;
                    }

                    if (index == first)
                    {
                        throw new InvalidOperationException("Unexpected structural layer command.");
                    }

                    int offset = textures.Count;
                    DrawingRecordCompilation2D segment = DrawingRecordCompiler2D.Compile(new DrawList2D(commands.Skip(first).Take(index - first).ToArray()), geometry with { LoadOp = AttachmentLoadOp.Load }, capabilities, cancellationToken, (slot, view) => inputDiscovered?.Invoke(offset + slot, view));
                    textures.AddRange(segment.Textures);
                    nodes.Add(new DrawingLayerNode.Segment(segment, offset, component));
                }
            }

            return nodes.ToArray();
        }

        DrawingLayerNode[] layers = Range(0, commands.Count, target);
        var root = new DrawingRecordCompilation2D(target, [], textures.ToArray(), []);
        return CreateInputStage(root, layers);
    }

    private static DrawingTargetInfo2D IntermediateGeometry(EffectPixelRect bounds, float scale) => new()
    {
        Description = new() { Width = (uint)bounds.Width, Height = (uint)bounds.Height, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled },
        PixelOrigin = new(bounds.X, bounds.Y),
        PixelScale = scale,
        LoadOp = AttachmentLoadOp.Clear,
    };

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

    private static DrawingState2D WithClip(DrawingState2D state, Rect2D? rectangle) => rectangle is Rect2D clip
        ? state with { Clip = state.Clip.Add(new ClipElement2D(ModelValidation2D.RectanglePath(clip), state.Transform, FillRule2D.NonZero)) }
        : state;
}
