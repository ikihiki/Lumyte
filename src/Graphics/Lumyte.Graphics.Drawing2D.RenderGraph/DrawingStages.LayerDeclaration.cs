using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.ImageEffects;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Connects frozen layer components using only ordinary common typed stages.</summary>
public static partial class DrawingStages
{
    internal static bool TryDeclareLayers(GraphicsPipelineTemplateBuilder builder, GraphicsValue<DrawInput> input, out GraphicsValue<DrawOutput> output)
    {
        if (!_inputSchemas.TryGetValue(input.Shape, out InputSchema? schema) || schema.Layers is null)
        {
            output = default;
            return false;
        }

        GraphicsResourceValue<IGraphicsTexture> root = input.Resource(schema.Fields[0]);
        var servicesContract = new GraphicsStageContract<DrawInput, EffectStageData>(input.Shape, new([]), [], [], GraphicsStageEffects.None);
        GraphicsValue<EffectStageData> services = builder.Stage("drawing2d.effect-services", input, new GraphicsCpuStage<DrawInput, EffectStageData>(servicesContract, (context, data) =>
        {
            context.Own(data.Resources.Retain(context.ExecutionDevice));
            return new(context.ExecutionDevice, data.EffectShaders, []);
        }));
        var effectContext = new EffectTemplateContext(EffectColorSemantic.DisplayLinear, services);
        GraphicsResourceValue<IGraphicsTexture>? fallback = null;
        var fallbackDescription = new TextureDesc { Width = 1, Height = 1, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled };

        GraphicsResourceValue<IGraphicsTexture> Allocate(TextureDesc description, string name)
        {
            var descriptor = GraphicsResourceDescriptor.Texture(description);
            var field = new GraphicsResourceField<EffectStageData, IGraphicsTexture>(name, descriptor, data => data.Images[0]);
            var contract = new GraphicsStageContract<EffectStageData, EffectStageData>(services.Shape, new([field]), [new(field, GraphicsResourceSource.Allocation(descriptor))], [], GraphicsStageEffects.None);
            GraphicsValue<EffectStageData> value = builder.Stage(name, services, new GraphicsCpuStage<EffectStageData, EffectStageData>(contract, (context, data) => new(data.Device, data.Shaders, [context.Output(field)])));
            return value.Resource(field);
        }

        void Clear(GraphicsResourceValue<IGraphicsTexture> image, DrawingTargetInfo2D geometry)
        {
            if (geometry.LoadOp == AttachmentLoadOp.Load)
            {
                return;
            }

            var descriptor = GraphicsResourceDescriptor.Texture(geometry.Description);
            var field = new GraphicsResourceField<DrawOutput, IGraphicsTexture>("clear-target", descriptor, value => value.Target);
            var view = new TextureViewDesc { MipLevelCount = 1, ArrayLayerCount = 1 };
            var contract = new GraphicsStageContract<DrawInput, DrawOutput>(input.Shape, new([field]), [new(field, GraphicsResourceSource.Logical(image))], [new(field, GraphicsAccessKind.Write, TextureState.ColorAttachment, new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite), new(view), discard: true)], GraphicsStageEffects.None);
            builder.Stage("drawing2d.initialize-target", input, new GraphicsRecordingStage<DrawInput, DrawOutput>(contract, (context, _) =>
            {
                GraphicsResourceValue<IGraphicsTexture> destination = context.Output(field);
                LRgba<double> color = geometry.ClearColor.ToLinear<double>().PremultiplyLinear<double>();
                using GraphicsPipelineRenderEncoder encoder = context.BeginRenderPass(new() { ColorAttachments = [new() { Texture = destination, ViewDesc = view, LoadOp = geometry.LoadOp, StoreOp = AttachmentStoreOp.Store, ClearValue = new(color.R, color.G, color.B, color.A) }] });
                encoder.End();
                return new(destination);
            }));
        }

        GraphicsResourceValue<IGraphicsTexture> Fallback()
        {
            if (fallback is null)
            {
                fallback = Allocate(fallbackDescription, "drawing2d.fallback");
                Clear(fallback.Value, new() { Description = fallbackDescription, LoadOp = AttachmentLoadOp.Clear });
            }

            return fallback.Value;
        }

        EffectTemplateImage Image(GraphicsResourceValue<IGraphicsTexture> image, TextureDesc description, EffectPixelRect bounds)
        {
            var field = new GraphicsResourceField<EffectStageData, IGraphicsTexture>("layer-image", GraphicsResourceDescriptor.Texture(description), data => data.Images[0]);
            var contract = new GraphicsStageContract<EffectStageData, EffectStageData>(services.Shape, new([field]), [new(field, GraphicsResourceSource.Logical(image))], [], GraphicsStageEffects.None);
            GraphicsValue<EffectStageData> value = builder.Stage("drawing2d.effect-input", services, new GraphicsCpuStage<EffectStageData, EffectStageData>(contract, (context, data) => new(data.Device, data.Shaders, [context.Output(field)])));
            return EffectTemplateImage.FromStage(value, field, bounds, EffectColorSemantic.DisplayLinear);
        }

        EffectTemplateImage Apply(ImageEffectPipeline? effects, EffectTemplateImage source)
        {
            EffectTemplateImage result = effects is null ? source : effects.Compose(builder, effectContext, [source]);
            if (result.ColorSemantic != EffectColorSemantic.DisplayLinear)
            {
                throw new NotSupportedException("Drawing layers require display-linear output semantics.");
            }

            return result;
        }

        void Segment(DrawingRecordCompilation2D definition, GraphicsResourceValue<IGraphicsTexture> destination, GraphicsResourceValue<IGraphicsTexture>[] sampled, DrawingCompositeDefinition? composite = null, Func<GraphicsPipelineTemplateBuilder, GraphicsValue<DrawInput>, GraphicsValue<DrawOutput>>? compose = null)
        {
            var fields = new GraphicsResourceField<DrawInput, IGraphicsTexture>[sampled.Length + 1];
            fields[0] = new("drawing2d.target", GraphicsResourceDescriptor.Texture(definition.Target.Description), data => data.Target);
            for (int index = 0; index < sampled.Length; index++)
            {
                int slot = index;
                fields[index + 1] = new($"drawing2d.image-{index}", GraphicsResourceDescriptor.Texture(definition.Textures[index].Texture), data => data.Images[slot]);
            }

            var shape = new GraphicsShape<DrawInput>(fields);
            GraphicsResourceOrigin[] origins = fields.Select((field, index) => new GraphicsResourceOrigin(field, GraphicsResourceSource.Logical(index == 0 ? destination : sampled[index - 1]))).ToArray();
            var contract = new GraphicsStageContract<DrawInput, DrawInput>(input.Shape, shape, origins, [], GraphicsStageEffects.None);
            _inputSchemas.Add(shape, new(fields, definition, Composite: composite));
            GraphicsValue<DrawInput> segment = builder.Stage("drawing2d.segment-input", input, new GraphicsCpuStage<DrawInput, DrawInput>(contract, (context, data) => new(context.Output(fields[0]), fields.Skip(1).Select(context.Output).ToArray(), data.Resources, data.EffectShaders, definition)));
            (compose ?? DrawingPipelineBuilder2D.Standard)(builder, segment);
        }

        void Composite(GraphicsResourceValue<IGraphicsTexture> destination, DrawingTargetInfo2D geometry, EffectTemplateImage source, DrawingState2D state, EffectTemplateImage? original = null, bool replace = false, CompositeMode2D? blendMode = null)
        {
            var program = new DrawingProgram2D(null, geometry);
            uint clipRoot = program.CompileClip(state);
            program.ValidateFiniteData();
            ScissorRect scissor = DrawingBounds2D.GetScissor(null, state, geometry, new(source.Bounds.X, source.Bounds.Y, source.Bounds.Width, source.Bounds.Height), original is not null, replace, program.Clip?.Bounds);
            if (scissor.Width == 0 || scissor.Height == 0)
            {
                return;
            }

            GraphicsResourceValue<IGraphicsTexture> empty = Fallback();
            GraphicsResourceValue<IGraphicsTexture> sourceValue = source.Value.Resource(source.Field!);
            GraphicsResourceValue<IGraphicsTexture> originalValue = original is { } old ? old.Value.Resource(old.Field!) : empty;
            var view = new TextureViewDesc { MipLevelCount = 1, ArrayLayerCount = 1 };
            DrawingTextureSchema2D[] textures = [new(source.Texture.Description, view), new(original?.Texture.Description ?? fallbackDescription, view), new(fallbackDescription, view)];
            var definition = new DrawingRecordCompilation2D(geometry with { LoadOp = AttachmentLoadOp.Load }, [], textures, []);
            var composite = new DrawingCompositeDefinition(program.Instructions.ToArray(), program.Data.Count == 0 ? [Vector4.Zero] : program.Data.ToArray(), clipRoot, scissor, source.Bounds, original?.Bounds ?? default, original is not null, replace, blendMode);
            Segment(definition, destination, [sourceValue, originalValue, empty], composite);
        }

        void Range(DrawingLayerNode[] nodes, GraphicsResourceValue<IGraphicsTexture> destination, DrawingTargetInfo2D geometry)
        {
            foreach (DrawingLayerNode node in nodes)
            {
                if (node is DrawingLayerNode.Segment segment)
                {
                    GraphicsResourceValue<IGraphicsTexture>[] sampled = Enumerable.Range(0, segment.Definition.Textures.Count).Select(index => input.Resource(schema.Fields[segment.FirstTexture + index + 1])).ToArray();
                    Segment(segment.Definition, destination, sampled, compose: segment.Compose);
                }
                else if (node is DrawingLayerNode.Layer layer)
                {
                    GraphicsResourceValue<IGraphicsTexture> image = Allocate(layer.Geometry.Description, "drawing2d.layer");
                    Clear(image, layer.Geometry);
                    Range(layer.Children, image, layer.Geometry with { LoadOp = AttachmentLoadOp.Load });
                    EffectTemplateImage effected = Apply(layer.Options.PipelineEffects, Image(image, layer.Geometry.Description, layer.Bounds));
                    if (layer.Options.Opacity != 1)
                    {
                        effected = ImageEffectPipeline.Create(new OpacityEffect(layer.Options.Opacity)).Compose(builder, effectContext, [effected]);
                    }

                    if (layer.Options.BlendMode == CompositeMode2D.SrcOver)
                    {
                        Composite(destination, geometry, effected, WithClip(layer.State, layer.Options.OutputClip));
                    }
                    else
                    {
                        var bounds = new EffectPixelRect((int)geometry.PixelOrigin.X, (int)geometry.PixelOrigin.Y, (int)geometry.Description.Width, (int)geometry.Description.Height);
                        DrawingTargetInfo2D captureGeometry = IntermediateGeometry(bounds, geometry.PixelScale);
                        GraphicsResourceValue<IGraphicsTexture> capture = Allocate(captureGeometry.Description, "drawing2d.blend-snapshot");
                        Clear(capture, captureGeometry);
                        Composite(capture, captureGeometry, Image(destination, geometry.Description, bounds), new(Matrix3x2.Identity, ClipStack2D.Empty), replace: true);
                        Composite(destination, geometry, effected, WithClip(layer.State, layer.Options.OutputClip), Image(capture, captureGeometry.Description, bounds), replace: true, blendMode: layer.Options.BlendMode);
                    }
                }
                else if (node is DrawingLayerNode.Backdrop backdrop)
                {
                    var bounds = new EffectPixelRect((int)geometry.PixelOrigin.X, (int)geometry.PixelOrigin.Y, (int)geometry.Description.Width, (int)geometry.Description.Height);
                    DrawingTargetInfo2D snapshotGeometry = IntermediateGeometry(bounds, geometry.PixelScale);
                    GraphicsResourceValue<IGraphicsTexture> snapshot = Allocate(snapshotGeometry.Description, "drawing2d.backdrop-snapshot");
                    Clear(snapshot, snapshotGeometry);
                    Composite(snapshot, snapshotGeometry, Image(destination, geometry.Description, bounds), new(Matrix3x2.Identity, ClipStack2D.Empty), replace: true);
                    EffectTemplateImage original = Image(snapshot, snapshotGeometry.Description, bounds);
                    EffectTemplateImage effected = Apply(backdrop.Options.PipelineEffects, original);
                    Composite(destination, geometry, effected, WithClip(backdrop.State, backdrop.Options.OutputBounds), original, replace: true);
                }
            }
        }

        Clear(root, schema.Definition.Target);
        Range(schema.Layers, root, schema.Definition.Target with { LoadOp = AttachmentLoadOp.Load });
        var finalField = new GraphicsResourceField<DrawOutput, IGraphicsTexture>("drawing2d.output", GraphicsResourceDescriptor.Texture(schema.Definition.Target.Description), value => value.Target);
        var finalContract = new GraphicsStageContract<DrawInput, DrawOutput>(input.Shape, new([finalField]), [new(finalField, GraphicsResourceSource.Logical(root))], [], GraphicsStageEffects.None);
        output = builder.Stage("drawing2d.layer-output", input, new GraphicsRecordingStage<DrawInput, DrawOutput>(finalContract, (context, _) => new(context.Output(finalField))));
        return true;
    }
}
