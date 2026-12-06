using Lumyte.Graphics.Text;

namespace Lumyte.Maps;

/// <summary>Application-shaped text snapshots and their exact font/size contract for one style layer.</summary>
public sealed partial class MapLibreTextCatalog
{
    /// <summary>Initializes a new instance of the <see cref="MapLibreTextCatalog"/> class.</summary>
    /// <param name="layouts">Up to 4096 exact text keys and immutable outline layouts.</param>
    /// <param name="fonts">Exact ordered MapLibre font names used to prepare the layouts.</param>
    /// <param name="size">Finite positive logical-pixel text size used during shaping.</param>
    /// <param name="layoutOptions">Exact wrapping, spacing and alignment used by the preparation backend.</param>
    public MapLibreTextCatalog(IReadOnlyDictionary<string, TextLayout2D> layouts, IReadOnlyList<string> fonts, float size = 16, MapLibreTextLayoutOptions? layoutOptions = null)
    {
        ArgumentNullException.ThrowIfNull(layouts);
        ArgumentNullException.ThrowIfNull(fonts);
        if (layouts.Count > 4096 || fonts.Count == 0 || fonts.Count > 32)
        {
            throw new ArgumentException("Prepared text requires bounded layouts and an ordered font stack.");
        }

        if (!float.IsFinite(size) || size <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(size));
        }

        // Snapshot once by the bounded index contract; never enumerate caller fonts twice.
        string[] fontCopy = new string[fonts.Count];
        for (int index = 0; index < fontCopy.Length; index++)
        {
            string font = fonts[index];
            if (string.IsNullOrWhiteSpace(font) || font.Length > 16384)
            {
                throw new ArgumentException("Prepared text requires bounded font names.", nameof(fonts));
            }

            fontCopy[index] = font;
        }

        var copy = new Dictionary<string, TextLayout2D>(StringComparer.Ordinal);
        foreach ((string text, TextLayout2D layout) in layouts)
        {
            if (copy.Count == 4096)
            {
                throw new ArgumentException("Prepared text exceeds the layout count limit.", nameof(layouts));
            }

            ArgumentException.ThrowIfNullOrWhiteSpace(text);
            ArgumentNullException.ThrowIfNull(layout);
            if (text.Length > 16384 || layout.Text != text)
            {
                throw new ArgumentException("Prepared layout keys must exactly match bounded layout text.", nameof(layouts));
            }

            copy.Add(text, layout);
        }

        Layouts = new System.Collections.ObjectModel.ReadOnlyDictionary<string, TextLayout2D>(copy);
        Fonts = Array.AsReadOnly(fontCopy);
        Size = size;
        LayoutOptions = layoutOptions ?? new();
    }

    /// <summary>Gets the immutable exact text-to-layout catalog.</summary>
    public IReadOnlyDictionary<string, TextLayout2D> Layouts { get; }

    /// <summary>Gets the immutable ordered font stack used for shaping.</summary>
    public IReadOnlyList<string> Fonts { get; }

    /// <summary>Gets the logical-pixel shaping size.</summary>
    public float Size { get; }

    /// <summary>Gets the immutable typographic contract used to prepare these snapshots.</summary>
    public MapLibreTextLayoutOptions LayoutOptions { get; }

    /// <summary>Prepares a bounded text catalog outside frame recording using an application-owned shaping backend.</summary>
    /// <param name="texts">Finite sequence of exact text keys; duplicates are shaped once.</param>
    /// <param name="fonts">Exact registered font stack, copied before invoking the backend.</param>
    /// <param name="prepare">Backend honoring text, fonts, size and options; it must observe cancellation.</param>
    /// <param name="size">Positive logical-pixel em size.</param>
    /// <param name="layoutOptions">Wrapping, spacing and alignment contract.</param>
    /// <param name="maxSnapshotBytes">Conservative estimated outline-snapshot budget.</param>
    /// <param name="cancellationToken">Preparation stop signal; checked before and after every backend call.</param>
    /// <returns>A copied catalog retaining no backend, delegate or font resource.</returns>
    public static MapLibreTextCatalog Prepare(IEnumerable<string> texts, IReadOnlyList<string> fonts, Func<string, IReadOnlyList<string>, float, MapLibreTextLayoutOptions, CancellationToken, TextLayout2D> prepare, float size = 16, MapLibreTextLayoutOptions? layoutOptions = null, long maxSnapshotBytes = 64 * 1024 * 1024, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(texts);
        ArgumentNullException.ThrowIfNull(prepare);
        cancellationToken.ThrowIfCancellationRequested();
        var empty = new MapLibreTextCatalog(new Dictionary<string, TextLayout2D>(), fonts, size, layoutOptions);
        if (maxSnapshotBytes <= 0 || !float.IsFinite(empty.LayoutOptions.MaxWidth * size) || !float.IsFinite(empty.LayoutOptions.LineHeight * size) || !float.IsFinite(empty.LayoutOptions.LetterSpacing * size))
        {
            throw new ArgumentOutOfRangeException(nameof(maxSnapshotBytes));
        }

        var layouts = new Dictionary<string, TextLayout2D>(StringComparer.Ordinal);
        long bytes = 0;
        long characters = 0;
        int inputs = 0;
        foreach (string text in texts)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (++inputs > 8192)
            {
                throw new InvalidOperationException("Text preparation input enumeration exceeds 8192 items.");
            }

            ArgumentException.ThrowIfNullOrWhiteSpace(text);
            if (text.Length > 16384)
            {
                throw new ArgumentException("Prepared text exceeds the character limit.");
            }

            if (layouts.ContainsKey(text))
            {
                continue;
            }

            characters += text.Length;
            if (layouts.Count >= 4096 || characters > 1024 * 1024)
            {
                throw new InvalidOperationException("Text preparation catalog limits exceeded.");
            }

            long baseBytes = checked(2048 + (2L * text.Length));
            if (baseBytes > maxSnapshotBytes - bytes)
            {
                throw new InvalidOperationException("Text preparation reservation exceeded before invoking the backend.");
            }

            TextLayout2D snapshot = prepare(text, empty.Fonts, size, empty.LayoutOptions, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(snapshot);
            if (snapshot.Text != text || snapshot.Drawings.Any(drawing => drawing is not TextGeometry2D geometry || geometry.Path is null || geometry.Paint is null))
            {
                throw new ArgumentException("Preparation must return matching immutable vector outline text.");
            }

            bytes = checked(bytes + baseBytes);
            foreach (TextGeometry2D geometry in snapshot.Geometry)
            {
                bytes = checked(bytes + 1024 + (192L * geometry.Path.Segments.Count));
            }

            if (bytes > maxSnapshotBytes)
            {
                throw new InvalidOperationException("Prepared text outline reservation exceeded.");
            }

            layouts.Add(text, snapshot);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new(layouts, empty.Fonts, size, empty.LayoutOptions);
    }
}
