using Lumyte.Graphics.Text;

namespace Lumyte.Maps;

/// <summary>Application-shaped text snapshots and their exact font/size contract for one style layer.</summary>
public sealed class MapLibreTextCatalog
{
    /// <summary>Initializes a new instance of the <see cref="MapLibreTextCatalog"/> class.</summary>
    /// <param name="layouts">Up to 4096 exact text keys and immutable outline layouts.</param>
    /// <param name="fonts">Exact ordered MapLibre font names used to prepare the layouts.</param>
    /// <param name="size">Finite positive logical-pixel text size used during shaping.</param>
    public MapLibreTextCatalog(IReadOnlyDictionary<string, TextLayout2D> layouts, IReadOnlyList<string> fonts, float size = 16)
    {
        ArgumentNullException.ThrowIfNull(layouts);
        ArgumentNullException.ThrowIfNull(fonts);
        if (layouts.Count > 4096 || fonts.Count == 0 || fonts.Count > 32 || fonts.Any(font => string.IsNullOrWhiteSpace(font) || font.Length > 16384))
        {
            throw new ArgumentException("Prepared text requires bounded layouts and an ordered font stack.");
        }

        if (!float.IsFinite(size) || size <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(size));
        }

        var copy = new Dictionary<string, TextLayout2D>(StringComparer.Ordinal);
        foreach ((string text, TextLayout2D layout) in layouts)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(text);
            ArgumentNullException.ThrowIfNull(layout);
            if (text.Length > 16384 || layout.Text != text)
            {
                throw new ArgumentException("Prepared layout keys must exactly match bounded layout text.", nameof(layouts));
            }

            copy.Add(text, layout);
        }

        Layouts = new System.Collections.ObjectModel.ReadOnlyDictionary<string, TextLayout2D>(copy);
        Fonts = Array.AsReadOnly(fonts.ToArray());
        Size = size;
    }

    /// <summary>Gets the immutable exact text-to-layout catalog.</summary>
    public IReadOnlyDictionary<string, TextLayout2D> Layouts { get; }

    /// <summary>Gets the immutable ordered font stack used for shaping.</summary>
    public IReadOnlyList<string> Fonts { get; }

    /// <summary>Gets the logical-pixel shaping size.</summary>
    public float Size { get; }
}
