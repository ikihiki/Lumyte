using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.ImageEffects;

/// <summary>Connects explicit logical image fields and borrowed preparation services between effect stages.</summary>
public sealed class EffectStageData
{
    /// <summary>Initializes a new instance of the <see cref="EffectStageData"/> class.</summary>
    /// <param name="device">The borrowed execution device service.</param>
    /// <param name="shaders">The borrowed shader provider.</param>
    /// <param name="images">Logical images declared individually by the stage schema.</param>
    /// <param name="state">Optional CPU component state; image resources must use declared fields.</param>
    public EffectStageData(IGraphicDevice device, ImageEffectShaders? shaders, IReadOnlyList<GraphicsResourceValue<IGraphicsTexture>> images, object? state = null)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(images);
        Device = device;
        Shaders = shaders;
        Images = Array.AsReadOnly(images.ToArray());
        State = state;
    }

    /// <summary>Gets the borrowed device service, not a frame image allocation.</summary>
    public IGraphicDevice Device { get; }

    /// <summary>Gets the borrowed shader provider.</summary>
    public ImageEffectShaders? Shaders { get; }

    /// <summary>Gets the logical images, each projected by an explicit resource field.</summary>
    public IReadOnlyList<GraphicsResourceValue<IGraphicsTexture>> Images { get; }

    /// <summary>Gets the CPU component state retained by its invocation.</summary>
    public object? State { get; }
}
