using Lumyte.Graphics.Text;
using Lumyte.Graphics.Text.Parley;

namespace Lumyte.Maps.Text.Parley;

/// <summary>Prepares MapLibre text with Lumyte's explicitly registered Parley fonts outside frame recording.</summary>
public static class MapLibreParleyText
{
    /// <summary>Shapes with the registered native backend and prepares owned true-distance fields without retaining the engine.</summary>
    /// <param name="engine">Caller-owned registered-font engine.</param>
    /// <param name="texts">Finite text demand shaped outside recording.</param>
    /// <param name="fonts">Exact ordered MapLibre font contract.</param>
    /// <param name="registeredFamilies">Explicit alias mapping to registered native families.</param>
    /// <param name="atlasOptions">Independent cumulative CPU atlas/generator budget and dimensions.</param>
    /// <param name="size">Logical preparation em size.</param>
    /// <param name="layoutOptions">Wrapping/spacing/line-height/justify contract.</param>
    /// <param name="maxOutlineSnapshotBytes">Independent source outline budget, summed by the host with atlas preparation residency.</param>
    /// <param name="cancellationToken">Stop signal between native shaping and bounded field generation calls.</param>
    /// <returns>CPU atlas ready for explicit upload and existing-owner binding; no automatic GPU ownership.</returns>
    public static MapLibreTextDistanceAtlas PrepareDistanceAtlas(ParleyTextEngine2D engine, IEnumerable<string> texts, IReadOnlyList<string> fonts, IReadOnlyDictionary<string, string> registeredFamilies, MapTextDistanceAtlasOptions atlasOptions, float size = 16, MapLibreTextLayoutOptions? layoutOptions = null, long maxOutlineSnapshotBytes = 64 * 1024 * 1024, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(atlasOptions);
        MapLibreTextCatalog outlines = Prepare(engine, texts, fonts, registeredFamilies, size, layoutOptions, maxOutlineSnapshotBytes, cancellationToken);
        return MapLibreTextDistanceAtlas.Prepare(outlines, atlasOptions, cancellationToken);
    }

    /// <summary>Shapes a bounded catalog with wrapping, line height and paragraph alignment.</summary>
    /// <param name="engine">Caller-owned registered-font engine; never retained or disposed here.</param>
    /// <param name="texts">Bounded plain texts, deduplicated by the catalog preparation pipeline.</param>
    /// <param name="fonts">Ordered MapLibre font names.</param>
    /// <param name="registeredFamilies">MapLibre names mapped to exact engine-registered family names.</param>
    /// <param name="size">Logical-pixel em size.</param>
    /// <param name="layoutOptions">Typographic wrapping, spacing and alignment contract.</param>
    /// <param name="maxSnapshotBytes">Estimated outline-snapshot reservation.</param>
    /// <param name="cancellationToken">Stop signal checked between native shaping calls.</param>
    /// <returns>A catalog independent of the engine and its registered font lifetimes.</returns>
    public static MapLibreTextCatalog Prepare(ParleyTextEngine2D engine, IEnumerable<string> texts, IReadOnlyList<string> fonts, IReadOnlyDictionary<string, string> registeredFamilies, float size = 16, MapLibreTextLayoutOptions? layoutOptions = null, long maxSnapshotBytes = 64 * 1024 * 1024, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(fonts);
        ArgumentNullException.ThrowIfNull(registeredFamilies);
        cancellationToken.ThrowIfCancellationRequested();
        var contract = new MapLibreTextCatalog(new Dictionary<string, TextLayout2D>(), fonts, size, layoutOptions);
        if (registeredFamilies.Count > 4096)
        {
            throw new NotSupportedException("Parley map preparation requires bounded font aliases.");
        }

        string[] families = contract.Fonts.Select(font => registeredFamilies.TryGetValue(font, out string? family) && !string.IsNullOrWhiteSpace(family)
            ? family : throw new ArgumentException($"Font alias is not registered: {font}.", nameof(registeredFamilies))).ToArray();
        var options = new ParleyTextOptions2D
        {
            FontFamily = families[0],
            FallbackFontFamilies = Array.AsReadOnly(families.Skip(1).ToArray()),
            FontSize = size,
            WrappingLength = contract.LayoutOptions.MaxWidth == 0 ? float.PositiveInfinity : contract.LayoutOptions.MaxWidth * size,
            LineHeight = contract.LayoutOptions.LineHeight,
            LetterSpacing = contract.LayoutOptions.LetterSpacing * size,
            Alignment = contract.LayoutOptions.Justify switch
            {
                "left" => ParleyTextAlignment2D.Left,
                "right" => ParleyTextAlignment2D.Right,
                _ => ParleyTextAlignment2D.Center,
            },
        };
        TextLayout2D Shape(string text, IReadOnlyList<string> stack, float em, MapLibreTextLayoutOptions requested, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return engine.CreateLayout(text, options);
        }

        return MapLibreTextCatalog.Prepare(texts, contract.Fonts, Shape, size, contract.LayoutOptions, maxSnapshotBytes, cancellationToken);
    }
}
