using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.ImageEffects;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Adapts logical premultiplied images to ordinary renderer preparation and recording components.</summary>
public static partial class DrawingStages
{
    internal static GraphicsInputStage<DrawingFrameInput2D, DrawInput> ImageInputStage(EffectImage image, DrawingTargetInfo2D target)
    {
        DrawingRecordCompiler2D.ValidateTarget(target);
        var program = new DrawingProgram2D(null, target);
        var state = new DrawingState2D(Matrix3x2.Identity, ClipStack2D.Empty);
        uint clip = program.CompileClip(state);
        program.ValidateFiniteData();
        ScissorRect scissor = DrawingBounds2D.GetScissor(null, state, target, new(image.Bounds.X, image.Bounds.Y, image.Bounds.Width, image.Bounds.Height), false, false, program.Clip?.Bounds);
        var view = new TextureViewDesc { MipLevelCount = 1, ArrayLayerCount = 1 };
        var sampled = new DrawingTextureSchema2D(image.Texture.Description, view);

        // The root compositor's unused original/mask bindings alias the source, not dummy native views.
        var definition = new DrawingRecordCompilation2D(target, [], [sampled, sampled, sampled], []);
        var composite = new DrawingCompositeDefinition(program.Instructions.ToArray(), program.Data.Count == 0 ? [Vector4.Zero] : program.Data.ToArray(), clip, scissor, image.Bounds, default, false, false);
        return CreateInputStage(definition, null, composite);
    }
}
