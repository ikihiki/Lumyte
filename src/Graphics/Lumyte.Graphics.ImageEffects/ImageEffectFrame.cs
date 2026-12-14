using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.ImageEffects;

/// <summary>Supplies typed borrowed images and services to one specialized effect input stage.</summary>
public sealed class ImageEffectFrame
{
    /// <summary>Initializes a new instance of the <see cref="ImageEffectFrame"/> class.</summary>
    /// <param name="device">The receiving plan's device.</param>
    /// <param name="inputs">The exact specialized input images, copied at admission.</param>
    /// <param name="shaders">The borrowed per-invocation shader provider.</param>
    public ImageEffectFrame(IGraphicDevice device, IReadOnlyList<EffectImage> inputs, ImageEffectShaders? shaders = null)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(inputs);
        Device = device;
        Inputs = Array.AsReadOnly(inputs.ToArray());
        Shaders = shaders;
    }

    /// <summary>Gets the borrowed receiving device service.</summary>
    public IGraphicDevice Device { get; }

    /// <summary>Gets the copied typed image inputs, whose allocations remain borrowed.</summary>
    public IReadOnlyList<EffectImage> Inputs { get; }

    /// <summary>Gets the borrowed shader provider.</summary>
    public ImageEffectShaders? Shaders { get; }
}
