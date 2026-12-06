using System.Collections.ObjectModel;
using Lumyte.Graphics.Text;

namespace Lumyte.Maps;

/// <summary>Prepared glyph-field catalogs preserving caller shaping metadata and external resource lifetimes.</summary>
public sealed partial class MapLibreTextCatalog
{
    internal IReadOnlyDictionary<string, MapPreparedGlyphRun>? GlyphRuns { get; private set; }

    /// <summary>Copies a finite text-key catalog of externally positioned SDF runs without converting fields into solid outlines.</summary>
    /// <param name="runs">At most4096 exact text keys and65536 total glyph quads.</param>
    /// <param name="fonts">Exact ordered font contract used by the external shaping/positioning backend.</param>
    /// <param name="size">Positive logical-pixel preparation size.</param>
    /// <param name="layoutOptions">Caller-honored wrapping/spacing/justify metadata.</param>
    /// <param name="maxSnapshotBytes">Positive cumulative run and copied catalog/binding metadata charge limit.</param>
    /// <param name="cancellationToken">Preparation stop signal.</param>
    /// <returns>A catalog borrowing field views/samplers through every consuming GPU completion, not owning them.</returns>
    public static MapLibreTextCatalog FromGlyphRuns(IReadOnlyDictionary<string, MapPreparedGlyphRun> runs, IReadOnlyList<string> fonts, float size = 16, MapLibreTextLayoutOptions? layoutOptions = null, long maxSnapshotBytes = 64 * 1024 * 1024, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(fonts);
        cancellationToken.ThrowIfCancellationRequested();
        if (runs.Count > 4096 || maxSnapshotBytes <= 0 || fonts.Count is < 1 or > 32 || !float.IsFinite(size) || size <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(runs));
        }

        cancellationToken.ThrowIfCancellationRequested();
        long bytes = 4096;
        if (bytes > maxSnapshotBytes)
        {
            throw new InvalidOperationException("Glyph catalog base reservation exceeded.");
        }

        string[] fontCopy = new string[fonts.Count];
        for (int index = 0; index < fontCopy.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string font = fonts[index];
            if (string.IsNullOrWhiteSpace(font) || font.Length > 16384)
            {
                throw new ArgumentException("Invalid prepared glyph font contract.");
            }

            bytes += 64 + (2L * font.Length);
            if (bytes > maxSnapshotBytes)
            {
                throw new InvalidOperationException("Glyph catalog font reservation exceeded.");
            }

            fontCopy[index] = font;
        }

        var copy = new Dictionary<string, MapPreparedGlyphRun>(StringComparer.Ordinal);
        var layouts = new Dictionary<string, TextLayout2D>(StringComparer.Ordinal);
        long glyphs = 0;
        foreach ((string text, MapPreparedGlyphRun run) in runs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(run);
            if (copy.Count == 4096 || text != run.Text)
            {
                throw new ArgumentException("Glyph catalog requires bounded exact text keys.");
            }

            glyphs += run.GlyphCount;
            bytes = checked(bytes + run.PreparationBytes + (256L * run.GlyphCount) + 512 + (2L * text.Length));
            if (glyphs > 65536 || bytes > maxSnapshotBytes)
            {
                throw new InvalidOperationException("Glyph catalog snapshot/binding reservation exceeded.");
            }

            copy.Add(text, run);
            layouts.Add(text, run.Layout);
        }

        if (bytes > maxSnapshotBytes)
        {
            throw new InvalidOperationException("Glyph catalog base reservation exceeded.");
        }

        var catalog = new MapLibreTextCatalog(layouts, fontCopy, size, layoutOptions) { GlyphRuns = new ReadOnlyDictionary<string, MapPreparedGlyphRun>(copy) };
        cancellationToken.ThrowIfCancellationRequested();
        return catalog;
    }
}
