using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Text;

/// <summary>Paint-independent outline effects in run coordinates.</summary>
public sealed record GlyphRunStyle2D
{
    /// <summary>Gets the full round stroke width in run units; zero disables the halo.</summary>
    public float HaloWidth { get; init; }

    /// <summary>Gets the halo color.</summary>
    public SRgba<float> HaloColor { get; init; } = new(1, 1, 1, 1);

    /// <summary>Gets an optional override for the context rendering quality.</summary>
    public TextRenderingQuality2D? Quality { get; init; }

    internal void Validate()
    {
        TextModelValidation2D.Finite(HaloWidth, nameof(HaloWidth));
        ArgumentOutOfRangeException.ThrowIfNegative(HaloWidth);
        TextModelValidation2D.Color(HaloColor, nameof(HaloColor));
        if (Quality is { } quality && quality is not (TextRenderingQuality2D.Auto or TextRenderingQuality2D.Fast or TextRenderingQuality2D.High))
        {
            throw new ArgumentOutOfRangeException(nameof(Quality));
        }
    }
}
