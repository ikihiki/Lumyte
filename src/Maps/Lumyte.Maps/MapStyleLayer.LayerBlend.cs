using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Maps;

/// <summary>Whole-pass blend policy, separate from feature paint graphs and group opacity.</summary>
public sealed partial class MapStyleLayer
{
    /// <summary>Gets the literal premultiplied-linear whole-layer blend mode.</summary>
    public CompositeMode2D LayerBlend { get; private set; } = CompositeMode2D.SrcOver;

    /// <summary>Copies a fill/line pass with a pinned MapLibre literal blend mode.</summary>
    /// <param name="mode">One of the17 style-spec names; expressions and non-style Porter-Duff operations reject.</param>
    /// <returns>An immutable pass; nonnormal modes require an isolated blend-capable canvas.</returns>
    public MapStyleLayer WithLayerBlend(string mode)
    {
        if (IsBackground || Label is not null || PointRadius is not null || CompanionLabel is not null)
        {
            throw new NotSupportedException("Layer blending requires a fill/line pass.");
        }

        CompositeMode2D blend = mode switch
        {
            "normal" => CompositeMode2D.SrcOver,
            "multiply" => CompositeMode2D.Multiply,
            "color" => CompositeMode2D.HslColor,
            "luminosity" => CompositeMode2D.HslLuminosity,
            "plus-lighter" => CompositeMode2D.Plus,
            "screen" => CompositeMode2D.Screen,
            "overlay" => CompositeMode2D.Overlay,
            "difference" => CompositeMode2D.Difference,
            "exclusion" => CompositeMode2D.Exclusion,
            "soft-light" => CompositeMode2D.SoftLight,
            "hard-light" => CompositeMode2D.HardLight,
            "darken" => CompositeMode2D.Darken,
            "lighten" => CompositeMode2D.Lighten,
            "color-dodge" => CompositeMode2D.ColorDodge,
            "color-burn" => CompositeMode2D.ColorBurn,
            "hue" => CompositeMode2D.HslHue,
            "saturation" => CompositeMode2D.HslSaturation,
            _ => throw new NotSupportedException("Unknown literal layer blend mode."),
        };
        return CopyLayerBlend(blend);
    }

    private MapStyleLayer CopyLayerBlend(CompositeMode2D blend)
    {
        var clone = (MapStyleLayer)MemberwiseClone();
        clone.LayerBlend = blend;
        return clone;
    }
}
