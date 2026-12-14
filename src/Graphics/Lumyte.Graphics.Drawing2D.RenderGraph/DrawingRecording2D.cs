using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.ImageEffects;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Groups borrowed commands and resources for one recording; commands are snapshotted at admission.</summary>
public sealed class DrawingRecording2D
{
    /// <summary>Initializes a new instance of the <see cref="DrawingRecording2D"/> class with flat commands.</summary>
    /// <param name="commands">The commands borrowed until admission completes.</param>
    /// <param name="target">The borrowed destination and geometry.</param>
    /// <param name="resources">The borrowed native shader service.</param>
    /// <param name="effectShaders">Optional borrowed effect shaders.</param>
    /// <param name="imageInput">Optional exact image state projection.</param>
    public DrawingRecording2D(DrawList2D commands, DrawingTarget2D target, DrawingPipelineResources2D resources, ImageEffectShaders? effectShaders = null, Func<IGraphicsTextureView, DrawingTextureInput2D>? imageInput = null)
    {
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(resources);
        (Commands, Target, Resources, EffectShaders, ImageInput) = (commands, target, resources, effectShaders, imageInput);
    }

    /// <summary>Initializes a new instance of the <see cref="DrawingRecording2D"/> class with layered commands.</summary>
    /// <param name="commands">The commands borrowed until admission completes.</param>
    /// <param name="target">The borrowed destination and geometry.</param>
    /// <param name="resources">The borrowed native shader service.</param>
    /// <param name="effectShaders">Optional borrowed effect shaders.</param>
    /// <param name="imageInput">Optional exact image state projection.</param>
    public DrawingRecording2D(RenderGraphDrawList2D commands, DrawingTarget2D target, DrawingPipelineResources2D resources, ImageEffectShaders? effectShaders = null, Func<IGraphicsTextureView, DrawingTextureInput2D>? imageInput = null)
        : this((commands ?? throw new ArgumentNullException(nameof(commands))).Commands, target, resources, effectShaders, imageInput)
    {
        Layers = commands;
    }

    internal DrawList2D Commands { get; }

    internal RenderGraphDrawList2D? Layers { get; }

    internal DrawingTarget2D Target { get; }

    internal DrawingPipelineResources2D Resources { get; }

    internal ImageEffectShaders? EffectShaders { get; }

    internal Func<IGraphicsTextureView, DrawingTextureInput2D>? ImageInput { get; }
}
