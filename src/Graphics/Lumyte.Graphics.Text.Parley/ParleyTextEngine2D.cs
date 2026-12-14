using System.Text;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text.Parley.Interop;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Text.Parley;

/// <summary>Owns explicitly registered fonts and Parley caches while producing independent vector layouts.</summary>
/// <remarks>Calls on one engine are serialized. Completed layouts retain no native fonts or engine resources.</remarks>
public sealed unsafe partial class ParleyTextEngine2D : IDisposable
{
    private const int MaximumFontBytes = 64 * 1024 * 1024;
    private const int MaximumUnicodeSources = 256;
    private static readonly ParleyFontFeature2D[] _mtsdfFeatures = [new("liga", 0), new("clig", 0), new("dlig", 0), new("hlig", 0)];
    private readonly object _sync = new();
    private readonly Dictionary<string, uint> _families = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<uint, string> _fontNames = [];
    private readonly ParleyEngineHandle _handle;
    private readonly Dictionary<uint, byte[]> _fontData = [];
    private readonly Dictionary<UnicodeSourceKey, UnicodeGlyphSource2D> _unicodeSources = [];
    private readonly Queue<UnicodeSourceKey> _unicodeSourceOrder = [];
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="ParleyTextEngine2D"/> class without reading operating-system fonts.</summary>
    public ParleyTextEngine2D()
    {
        if (NativeMethods.lp_abi_version() != 2)
        {
            throw new NotSupportedException("The loaded Parley native library has an incompatible ABI.");
        }

        LpEngine* engine = null;
        ParleyNativeStatus.Check(NativeMethods.lp_engine_new(&engine));
        if (engine is null)
        {
            throw new InvalidOperationException("The native text engine returned an empty owner.");
        }

        _handle = new ParleyEngineHandle((nint)engine);
    }

    /// <summary>Copies one TrueType or OpenType face from the stream's current position into the engine.</summary>
    /// <param name="stream">A readable font stream which remains owned by the caller.</param>
    /// <returns>The family name to use in paragraph and fallback settings.</returns>
    public string AddFont(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var buffer = new MemoryStream();
        byte[] chunk = new byte[81920];
        int count;
        while ((count = stream.Read(chunk)) != 0)
        {
            if (buffer.Length + count > MaximumFontBytes)
            {
                throw new ArgumentException("Font data exceeds the 64 MiB registration limit.", nameof(stream));
            }

            buffer.Write(chunk, 0, count);
        }

        return AddFont(buffer.GetBuffer().AsSpan(0, checked((int)buffer.Length)));
    }

    /// <summary>Copies one TrueType or OpenType face into the engine.</summary>
    /// <param name="fontData">Complete face bytes, copied before returning.</param>
    /// <returns>The registered family name.</returns>
    public string AddFont(ReadOnlySpan<byte> fontData)
    {
        if (fontData.Length > MaximumFontBytes)
        {
            throw new ArgumentException("Font data exceeds the 64 MiB registration limit.", nameof(fontData));
        }

        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            bool addedReference = false;
            _handle.DangerousAddRef(ref addedReference);
            try
            {
                var engine = (LpEngine*)_handle.DangerousGetHandle();
                uint id = 0;
                fixed (byte* bytes = fontData)
                {
                    ParleyNativeStatus.Check(NativeMethods.lp_font_add(engine, bytes, (nuint)fontData.Length, &id));
                }

                byte* name = null;
                nuint length = 0;
                ParleyNativeStatus.Check(NativeMethods.lp_font_name(engine, id, &name, &length));
                if (length > int.MaxValue || name is null)
                {
                    throw new InvalidDataException("The native font family name is invalid.");
                }

                string family = Encoding.UTF8.GetString(new ReadOnlySpan<byte>(name, (int)length));
                _families[family] = id;
                _fontNames[id] = family;
                _fontData[id] = fontData.ToArray();
                _fontRevision++;
                return family;
            }
            finally
            {
                if (addedReference)
                {
                    _handle.DangerousRelease();
                }
            }
        }
    }

    /// <summary>Shapes a paragraph and copies its outlines and color paints into a reusable 2D snapshot.</summary>
    /// <param name="text">Plain Unicode text; markup is not interpreted.</param>
    /// <param name="options">Paragraph settings; null selects defaults and the first registered font.</param>
    /// <param name="paint">Paint in paragraph coordinates, also used for COLR currentColor; null selects black.</param>
    /// <returns>A snapshot usable after disposing this engine.</returns>
    public TextLayout2D CreateLayout(string text, ParleyTextOptions2D? options = null, PaintGraph2D? paint = null)
        => CreateDetailedLayout(text, options, paint).Layout;

    /// <summary>Shapes a paragraph while retaining font, glyph and source-cluster information.</summary>
    /// <param name="text">Plain Unicode text; malformed UTF-16 is rejected.</param>
    /// <param name="options">Paragraph settings, copied during this call.</param>
    /// <param name="paint">Paint in paragraph coordinates; null selects black.</param>
    /// <returns>The independent vector layout and positioned glyph metadata.</returns>
    public ParleyTextLayout2D CreateDetailedLayout(string text, ParleyTextOptions2D? options = null, PaintGraph2D? paint = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        options ??= new ParleyTextOptions2D();
        options = options with
        {
            FallbackFontFamilies = options.FallbackFontFamilies?.ToArray() ?? throw new ArgumentNullException(nameof(options.FallbackFontFamilies)),
            FontFeatures = SnapshotFeatures(options),
            FontVariations = options.FontVariations?.ToArray() ?? throw new ArgumentNullException(nameof(options.FontVariations)),
            TextRuns = options.TextRuns?.ToArray() ?? throw new ArgumentNullException(nameof(options.TextRuns)),
        };
        if (options.NormalizeForMtsdf)
        {
            if (options.IncludeEditingGeometry || options.TextRuns.Count != 0)
            {
                throw new NotSupportedException("MTSDF normalization cannot change styled or editing source offsets.");
            }

            text = NormalizeMtsdfText(text);
        }

        var source = new Utf8Text2D(text);
        ValidateOptions(options);
        paint ??= PaintGraph2D.Solid(new SRgba<float>(0, 0, 0, 1));

        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_families.Count == 0)
            {
                throw new InvalidOperationException("Register at least one font before creating a layout.");
            }

            uint fontId = options.FontFamily is null ? _fontNames.First().Key : FindFont(options.FontFamily);
            uint[] fallbacks = options.FallbackFontFamilies.Select(FindFont).ToArray();
            LpFeature[] features = NativeFeatures(options);
            LpVariation[] variations = NativeVariations(options);
            var paints = new List<PaintGraph2D> { paint };
            LpSpan[] spans = options.TextRuns.Select(run => CreateSpan(run, text, source, paints)).ToArray();
            bool addedReference = false;
            _handle.DangerousAddRef(ref addedReference);
            try
            {
                return CreateNativeLayout(source, text, options, fontId, fallbacks, features, variations, spans, paints);
            }
            finally
            {
                if (addedReference)
                {
                    _handle.DangerousRelease();
                }
            }
        }
    }

    /// <summary>Releases registered native fonts and caches while preserving completed layout snapshots.</summary>
    public void Dispose()
    {
        lock (_sync)
        {
            if (!_disposed)
            {
                _disposed = true;
                _handle.Dispose();
                _unicodeSources.Clear();
                _unicodeSourceOrder.Clear();
                _fontData.Clear();
            }
        }
    }

    // The atlas needs the single, unplaced outline only. Each scalar still goes
    // through Parley in isolation, so combining marks and contextual forms never
    // interact across cells. Only the options and pinned buffers span the range.
    internal void LoadIsolatedGlyphs(int firstScalar, GlyphShape2D?[] shapes, ParleyTextOptions2D options)
    {
        ValidateOptions(options);
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            uint fontId = FindFont(options.FontFamily!);
            LpFeature[] features = NativeFeatures(options);
            LpVariation[] variations = NativeVariations(options);
            byte[] locale = Encoding.UTF8.GetBytes(options.Locale ?? string.Empty);
            Span<byte> utf8 = stackalloc byte[4];
            var builder = new PathBuilder2D();
            bool addedReference = false;
            _handle.DangerousAddRef(ref addedReference);
            try
            {
                fixed (byte* textBytes = utf8, localeBytes = locale)
                {
                    fixed (LpFeature* featureValues = features)
                    {
                        fixed (LpVariation* variationValues = variations)
                        {
                            LpOptions settings = NativeOptions(options, fontId, featureValues, features.Length, variationValues, variations.Length, localeBytes, locale.Length);
                            for (int i = 0; i < shapes.Length; i++)
                            {
                                if (!Rune.TryCreate(firstScalar + i, out Rune scalar) || Rune.IsControl(scalar))
                                {
                                    continue;
                                }

                                int length = scalar.EncodeToUtf8(utf8);
                                LpLayout* layout = CreateLayoutOwner(textBytes, length, settings, null, 0);
                                try
                                {
                                    LpLayoutView view = default;
                                    ParleyNativeStatus.Check(NativeMethods.lp_layout_view(layout, &view));
                                    shapes[i] = ImportIsolatedGlyph(view, scalar, fontId, options, builder);
                                }
                                finally
                                {
                                    NativeMethods.lp_layout_free(layout);
                                }
                            }
                        }
                    }
                }
            }
            finally
            {
                if (addedReference)
                {
                    _handle.DangerousRelease();
                }
            }
        }
    }

    private static ParleyFontFeature2D[] SnapshotFeatures(ParleyTextOptions2D options)
    {
        ArgumentNullException.ThrowIfNull(options.FontFeatures, nameof(options.FontFeatures));
        if (!options.NormalizeForMtsdf)
        {
            return options.FontFeatures.ToArray();
        }

        return options.FontFeatures.Count == 0 ? _mtsdfFeatures : [.. _mtsdfFeatures, .. options.FontFeatures];
    }

    private static string NormalizeMtsdfText(string text)
    {
        // Check the original input before normalization changes its byte length.
        Utf8Text2D.ValidateLength(text);
        StringBuilder? expanded = null;
        int start = 0;
        for (int index = 0; index < text.Length; index++)
        {
            // Only these BMP presentation forms receive compatibility expansion.
            // All other text, including surrogate pairs, passes through as a slice.
            char value = text[index];
            if (value is (>= '\ufb00' and <= '\ufdff') or (>= '\ufe70' and <= '\ufefc'))
            {
                expanded ??= new StringBuilder(text.Length);
                expanded.Append(text, start, index - start);
                expanded.Append(value.ToString().Normalize(NormalizationForm.FormKC));
                start = index + 1;
            }
        }

        if (expanded is not null)
        {
            text = expanded.Append(text, start, text.Length - start).ToString();
        }

        return text.Normalize(NormalizationForm.FormC);
    }

    private static LpFeature[] NativeFeatures(ParleyTextOptions2D options)
        => options.FontFeatures.Select(static feature => new LpFeature { tag = Utf8Text2D.FontTag(feature.Tag), value = feature.Value }).ToArray();

    private static LpVariation[] NativeVariations(ParleyTextOptions2D options)
        => options.FontVariations.Select(static variation => new LpVariation { tag = Utf8Text2D.FontTag(variation.Tag), value = variation.Value }).ToArray();

    private static LpOptions NativeOptions(ParleyTextOptions2D options, uint fontId, LpFeature* featureValues, int featureCount, LpVariation* variationValues, int variationCount, byte* localeBytes, int localeLength)
        => new()
        {
            font_size = options.FontSize,
            max_width = float.IsPositiveInfinity(options.WrappingLength) ? 0 : options.WrappingLength,
            line_height = options.LineHeight,
            font_id = fontId,
            alignment = (uint)options.Alignment,
            direction = (uint)options.BaseDirection,
            palette_index = (uint)options.ColorPaletteIndex,
            decorations = (uint)options.Decorations,
            editing = options.IncludeEditingGeometry ? 1u : 0u,
            features = featureValues,
            feature_count = (nuint)featureCount,
            variations = variationValues,
            variation_count = (nuint)variationCount,
            locale = localeBytes,
            locale_len = (nuint)localeLength,
        };

    private static void ValidateOptions(ParleyTextOptions2D options)
    {
        Positive(options.FontSize, nameof(options.FontSize));
        Positive(options.LineHeight, nameof(options.LineHeight));
        if (!float.IsFinite(options.LetterSpacing) || Math.Abs(options.LetterSpacing) > 1024)
        {
            throw new ArgumentOutOfRangeException(nameof(options.LetterSpacing));
        }

        if (float.IsNaN(options.WrappingLength) || options.WrappingLength <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options.WrappingLength));
        }

        if (!Enum.IsDefined(options.Alignment) || !Enum.IsDefined(options.BaseDirection))
        {
            throw new ArgumentOutOfRangeException(nameof(options));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(options.ColorPaletteIndex);
        Decorations(options.Decorations);
        ArgumentNullException.ThrowIfNull(options.FallbackFontFamilies);
        ArgumentNullException.ThrowIfNull(options.FontFeatures);
        ArgumentNullException.ThrowIfNull(options.FontVariations);
        ArgumentNullException.ThrowIfNull(options.TextRuns);
        if (options.Locale is string locale && (locale.Length is 0 or > 255 || locale.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '-')))
        {
            throw new ArgumentException("Locale must be a BCP 47 language tag.", nameof(options.Locale));
        }

        foreach (ParleyFontFeature2D feature in options.FontFeatures)
        {
            if (feature.Value > ushort.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(options.FontFeatures), "Feature values must fit an unsigned sixteen-bit number.");
            }
        }

        foreach (ParleyFontVariation2D variation in options.FontVariations)
        {
            if (!float.IsFinite(variation.Value))
            {
                throw new ArgumentOutOfRangeException(nameof(options.FontVariations));
            }
        }
    }

    private static void Positive(float value, string name)
    {
        if (!float.IsFinite(value) || value <= 0)
        {
            throw new ArgumentOutOfRangeException(name, "The value must be positive and finite.");
        }
    }

    private static void Decorations(ParleyTextDecorations2D value)
    {
        if ((value & ~(ParleyTextDecorations2D.Underline | ParleyTextDecorations2D.Strikethrough | ParleyTextDecorations2D.Overline)) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(value));
        }
    }

    private uint FindFont(string family)
    {
        ArgumentNullException.ThrowIfNull(family);
        return _families.TryGetValue(family, out uint id) ? id : throw new ArgumentException($"The font family '{family}' has not been registered.", nameof(family));
    }

    private LpSpan CreateSpan(ParleyTextRun2D run, string text, Utf8Text2D source, List<PaintGraph2D> paints)
    {
        ArgumentNullException.ThrowIfNull(run);
        if (run.Start < 0 || run.End < run.Start || run.End > text.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(run), "Text-run ranges must be ordered UTF-16 indices inside the text.");
        }

        if (run.FontSize is float size)
        {
            Positive(size, nameof(run.FontSize));
        }

        if (run.FontWeight is float weight && (!float.IsFinite(weight) || weight < 1 || weight > 1000))
        {
            throw new ArgumentOutOfRangeException(nameof(run.FontWeight));
        }

        if (run.Decorations is ParleyTextDecorations2D decorations)
        {
            Decorations(decorations);
        }

        uint brush = uint.MaxValue;
        if (run.Paint is not null)
        {
            brush = checked((uint)paints.Count);
            paints.Add(run.Paint);
        }

        return new LpSpan
        {
            start = checked((uint)source.Utf8Offset(run.Start)),
            end = checked((uint)source.Utf8Offset(run.End)),
            font_id = run.FontFamily is null ? uint.MaxValue : FindFont(run.FontFamily),
            brush_index = brush,
            font_size = run.FontSize ?? 0,
            weight = run.FontWeight ?? 0,
            italic = run.Italic.HasValue ? run.Italic.Value ? 1u : 0u : 2,
            decorations = run.Decorations.HasValue ? (uint)run.Decorations.Value : uint.MaxValue,
        };
    }

    private LpLayout* CreateLayoutOwner(byte* text, int length, LpOptions settings, LpSpan* spans, int spanCount, float letterSpacing = 0)
    {
        LpLayout* layout = null;
        if (letterSpacing == 0)
        {
            ParleyNativeStatus.Check(NativeMethods.lp_layout_create((LpEngine*)_handle.DangerousGetHandle(), text, (nuint)length, &settings, spans, (nuint)spanCount, &layout));
        }
        else
        {
            ParleyNativeStatus.Check(NativeMethods.lp_layout_create_with_spacing((LpEngine*)_handle.DangerousGetHandle(), text, (nuint)length, &settings, spans, (nuint)spanCount, letterSpacing, &layout));
        }

        if (layout is null)
        {
            throw new InvalidOperationException("The native engine returned an empty layout owner.");
        }

        return layout;
    }

    private GlyphShape2D? ImportIsolatedGlyph(LpLayoutView view, Rune scalar, uint fontId, ParleyTextOptions2D options, PathBuilder2D builder)
    {
        ReadOnlySpan<LpGlyph> glyphs = ParleyLayoutImporter2D.Buffer(view.glyphs, view.glyph_count);
        ReadOnlySpan<LpPathSegment> paths = ParleyLayoutImporter2D.Buffer(view.paths, view.path_count);
        _ = checked((int)view.line_count);
        if (glyphs.Length == 0 && view.decoration_count == 0)
        {
            return null;
        }

        if (glyphs is [var glyph] && glyph.font_id == fontId && glyph.flags == 0 && glyph.brush_index == 0
            && glyph.cluster_start == 0 && glyph.cluster_end == scalar.Utf8SequenceLength && view.decoration_count == 0)
        {
            if (glyph.path_count == 0)
            {
                return null;
            }

            ReadOnlySpan<LpPathSegment> outline = ParleyLayoutImporter2D.Range(paths, glyph.path_start, glyph.path_count);
            GlyphShape2D shape = ParleyGlyphShapeCache2D.Share(outline, builder);
            return glyph.glyph_id == 0 ? null : shape;
        }

        // Preserve the full importer's validation of color paints and unusual clusters.
        string text = scalar.ToString();
        var paint = PaintGraph2D.Solid(new SRgba<float>(0, 0, 0, 1));
        ParleyTextLayout2D snapshot = ParleyLayoutImporter2D.Import(text, new(text), view, [paint], _fontNames, id => UnicodeSource(id, options));
        return snapshot.Glyphs is [{ GlyphId: not 0, IsColor: false }] && snapshot.Layout.Geometry is [{ Glyph: { } placed }]
            ? placed.Shape : null;
    }

    private ParleyTextLayout2D CreateNativeLayout(Utf8Text2D source, string text, ParleyTextOptions2D options, uint fontId, uint[] fallbacks, LpFeature[] features, LpVariation[] variations, LpSpan[] spans, IReadOnlyList<PaintGraph2D> paints)
    {
        byte[] locale = Encoding.UTF8.GetBytes(options.Locale ?? string.Empty);
        fixed (byte* textBytes = source.Bytes, localeBytes = locale)
        {
            fixed (uint* fallbackIds = fallbacks)
            {
                fixed (LpFeature* featureValues = features)
                {
                    fixed (LpVariation* variationValues = variations)
                    {
                        fixed (LpSpan* spanValues = spans)
                        {
                            LpOptions settings = NativeOptions(options, fontId, featureValues, features.Length, variationValues, variations.Length, localeBytes, locale.Length);
                            settings.fallback_font_ids = fallbackIds;
                            settings.fallback_font_count = (nuint)fallbacks.Length;
                            LpLayout* layout = CreateLayoutOwner(textBytes, source.Bytes.Length, settings, spanValues, spans.Length, options.LetterSpacing);
                            using var owner = new ParleyLayoutHandle((nint)layout);
                            LpLayoutView view = default;
                            ParleyNativeStatus.Check(NativeMethods.lp_layout_view(layout, &view));
                            ParleyTextLayout2D snapshot = ParleyLayoutImporter2D.Import(text, source, view, paints, _fontNames, id => UnicodeSource(id, options));
                            LpEditingView editing = default;
                            ParleyNativeStatus.Check(NativeMethods.lp_layout_editing_view(layout, &editing));
                            if (editing.caret_count > 2097154 || editing.range_count > 2097152)
                            {
                                throw new InvalidDataException("The text editing geometry limit was exceeded.");
                            }

                            if (editing.caret_count == 0 && editing.range_count == 0)
                            {
                                return snapshot;
                            }

                            var carets = new List<ParleyCaret2D>();
                            for (nuint i = 0; i < editing.caret_count; i++)
                            {
                                LpCaret caret = editing.carets[i];
                                carets.Add(new(source.Utf16Offset(caret.index), caret.affinity != 0, new(caret.x, caret.y, caret.width, caret.height), source.Utf16Offset(caret.previous_index), caret.previous_affinity != 0, source.Utf16Offset(caret.next_index), caret.next_affinity != 0));
                            }

                            var ranges = new List<ParleySelectionRect2D>();
                            for (nuint i = 0; i < editing.range_count; i++)
                            {
                                LpSelectionRect range = editing.ranges[i];
                                int start = source.Utf16Offset(range.start);
                                ranges.Add(new(start, source.Utf16Offset(range.end) - start, new(range.x, range.y, range.width, range.height)));
                            }

                            snapshot = new(snapshot.Layout, snapshot.Glyphs, carets, ranges);
                            GC.KeepAlive(owner);
                            return snapshot;
                        }
                    }
                }
            }
        }
    }

    private UnicodeGlyphSource2D UnicodeSource(uint id, ParleyTextOptions2D options)
    {
        // Layout and isolated-glyph options already own snapshots. Compare those
        // values directly rather than formatting the feature lists for each label.
        var key = new UnicodeSourceKey(
            id,
            options.Locale,
            options.FontFeatures as ParleyFontFeature2D[] ?? options.FontFeatures.ToArray(),
            options.FontVariations as ParleyFontVariation2D[] ?? options.FontVariations.ToArray());
        if (!_unicodeSources.TryGetValue(key, out UnicodeGlyphSource2D? source))
        {
            // Only the lookup is bounded. Existing layouts keep their source alive.
            if (_unicodeSources.Count >= MaximumUnicodeSources)
            {
                _unicodeSources.Remove(_unicodeSourceOrder.Dequeue());
            }

            source = new ParleyUnicodeGlyphSource2D(_fontData[id], options with { FallbackFontFamilies = [], TextRuns = [] });
            _unicodeSources.Add(key, source);
            _unicodeSourceOrder.Enqueue(key);
        }

        return source;
    }

    private readonly record struct UnicodeSourceKey(uint FontId, string? Locale, ParleyFontFeature2D[] Features, ParleyFontVariation2D[] Variations)
    {
        public bool Equals(UnicodeSourceKey other)
            => FontId == other.FontId && Locale == other.Locale
            && Features.AsSpan().SequenceEqual(other.Features) && Variations.AsSpan().SequenceEqual(other.Variations);

        public override int GetHashCode()
        {
            HashCode hash = default;
            hash.Add(FontId);
            hash.Add(Locale);
            foreach (ParleyFontFeature2D feature in Features)
            {
                hash.Add(feature);
            }

            foreach (ParleyFontVariation2D variation in Variations)
            {
                hash.Add(variation);
            }

            return hash.ToHashCode();
        }
    }
}
