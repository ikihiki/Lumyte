using System.Runtime.CompilerServices;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.ImageEffects;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Creates drawing components with immutable stage-local resource contracts.</summary>
public static partial class DrawingStages
{
    private static readonly ConditionalWeakTable<GraphicsShape<DrawInput>, InputSchema> _inputSchemas = new();

    /// <summary>Projects only the builtin drawing destination from its exact input schema.</summary>
    /// <param name="input">The definition-local drawing input edge.</param>
    /// <returns>The logical target identity.</returns>
    public static GraphicsResourceValue<IGraphicsTexture> Target(GraphicsValue<DrawInput> input)
    {
        if (!_inputSchemas.TryGetValue(input.Shape, out InputSchema? schema))
        {
            throw new ArgumentException("Input does not have a builtin drawing acquisition schema.", nameof(input));
        }

        return input.Resource(schema.Fields[0]);
    }

    /// <summary>Copies builtin drawing data and declares an explicit per-frame acquisition stage.</summary>
    /// <param name="list">The recording borrowed during authoring only.</param>
    /// <param name="target">The fixed target geometry.</param>
    /// <param name="capabilities">The immutable device capability schema.</param>
    /// <param name="cancellationToken">Cancellation before native preparation.</param>
    /// <param name="inputDiscovered">Visits original views during compilation only, in fixed input order.</param>
    /// <returns>A constructible input stage with its own acquisition contract.</returns>
    internal static GraphicsInputStage<DrawingFrameInput2D, DrawInput> InputStage(DrawList2D list, DrawingTargetInfo2D target, DeviceCaps capabilities, CancellationToken cancellationToken = default, Action<int, IGraphicsTextureView>? inputDiscovered = null)
    {
        DrawingRecordCompilation2D definition = DrawingRecordCompiler2D.Compile(list, target, capabilities, cancellationToken, inputDiscovered);
        return CreateInputStage(definition, null);
    }

    internal static GraphicsInputStage<DrawingFrameInput2D, DrawInput> RetainedInputStage(DrawingRecordCompilation2D definition, bool preserve, Action prepared, DrawingPlacement2D? placement = null, ScissorRect? scissor = null)
        => CreateInputStage(definition, null, preserve: preserve, prepared: prepared, placement: placement, scissor: scissor);

    private static GraphicsInputStage<DrawingFrameInput2D, DrawInput> CreateInputStage(DrawingRecordCompilation2D definition, DrawingLayerNode[]? layers, DrawingCompositeDefinition? composite = null, bool preserve = false, Action? prepared = null, DrawingPlacement2D? placement = null, ScissorRect? scissor = null)
    {
        TextureDesc[] descriptions = new[] { definition.Target.Description }.Concat(definition.Textures.Select(image => image.Texture)).ToArray();
        var native = new GraphicsNativeOrLinkedTextureField<DrawingFrameInput2D>[descriptions.Length];
        var fields = new GraphicsResourceField<DrawInput, IGraphicsTexture>[descriptions.Length];
        var origins = new GraphicsResourceOrigin[descriptions.Length];
        for (int index = 0; index < descriptions.Length; index++)
        {
            int slot = index;
            var descriptor = GraphicsResourceDescriptor.Texture(descriptions[index]);
            string name = index == 0 ? "drawing2d.target" : $"drawing2d.image-{index - 1}";
            DrawingTextureInput2D Image(DrawingFrameInput2D frame) => slot == 0 ? frame.Target : frame.Textures[slot - 1];
            native[index] = new(name, descriptor, frame => Image(frame).Texture, frame => new(Image(frame).InitialState, Image(frame).InitialScope), frame => Image(frame).Linked);
            fields[index] = new(name, descriptor, value => slot == 0 ? value.Target : value.Images[slot - 1]);
            origins[index] = new(fields[index], GraphicsResourceSource.Field(native[index]));
        }

        var services = new GraphicsInputField<DrawingFrameInput2D, (DrawingPipelineResources2D Resources, ImageEffectShaders? Shaders)>("drawing2d.services", frame => (frame.Resources, frame.EffectShaders));
        var output = new GraphicsShape<DrawInput>(fields);
        var contract = new GraphicsStageContract<DrawingFrameInput2D, DrawInput>(
            new([.. native, services]),
            output,
            origins,
            [],
            GraphicsStageEffects.None,
            inputProjection: projection =>
            {
                (DrawingPipelineResources2D resources, ImageEffectShaders? shaders) = projection.Value(services);
                return new(projection.Resource(native[0]), native.Skip(1).Select(projection.Resource).ToArray(), resources, shaders, definition);
            },
            validateInput: frame =>
            {
                ArgumentNullException.ThrowIfNull(frame);
                if (frame.Textures.Count != definition.Textures.Count)
                {
                    throw new ArgumentException("Frame image count differs from the frozen drawing schema.", nameof(frame));
                }
            });
        _inputSchemas.Add(output, new(fields, definition, layers, composite, preserve, prepared, placement, scissor));
        return new(contract);
    }

    private sealed record InputSchema(GraphicsResourceField<DrawInput, IGraphicsTexture>[] Fields, DrawingRecordCompilation2D Definition, DrawingLayerNode[]? Layers = null, DrawingCompositeDefinition? Composite = null, bool Preserve = false, Action? Prepared = null, DrawingPlacement2D? Placement = null, ScissorRect? Scissor = null);
}
