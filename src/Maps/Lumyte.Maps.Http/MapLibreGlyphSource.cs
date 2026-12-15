using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Lumyte.Maps.Http;

/// <summary>Original-scope glyph URL selection with a narrowly encoded font-stack path segment.</summary>
public sealed class MapLibreGlyphSource
{
    private readonly Uri _directory;
    private readonly HttpMvtPolicy _policy;

    private MapLibreGlyphSource(Uri directory, HttpMvtPolicy policy)
    {
        _directory = directory;
        _policy = policy;
    }

    /// <summary>Selects the standard trailing font-stack/range PBF template without acquiring glyphs.</summary>
    /// <param name="json">Version8 style, at most4Mi characters/depth32.</param>
    /// <param name="styleUri">Original policy-scoped style URL.</param>
    /// <param name="policy">Immutable original origin/directory restriction.</param>
    /// <param name="cancellationToken">Preparation stop signal.</param>
    /// <returns>A copied declaration, or null if glyphs is absent.</returns>
    public static MapLibreGlyphSource? Parse(string json, Uri styleUri, HttpMvtPolicy policy, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(styleUri);
        cancellationToken.ThrowIfCancellationRequested();
        policy.Validate(styleUri);
        if (json.Length > 4 * 1024 * 1024 || styleUri.AbsoluteUri.Length > 2048)
        {
            throw new ArgumentException("Glyph declaration capacity exceeded.");
        }

        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 32 });
        JsonElement root = document.RootElement;
        if (root.GetProperty("version").GetInt32() != 8)
        {
            throw new NotSupportedException("Only version8 glyph declarations are supported.");
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty property in root.EnumerateObject())
        {
            if (names.Count == 64 || property.Name.Length > 256 || !names.Add(property.Name))
            {
                throw new ArgumentException("Duplicate or oversized glyph style declaration.");
            }
        }

        if (!root.TryGetProperty("glyphs", out JsonElement value))
        {
            return null;
        }

        const string Tail = "/{fontstack}/{range}.pbf";
        if (value.ValueKind != JsonValueKind.String || value.GetString() is not { Length: > 0 and <= 2048 } address || !address.EndsWith(Tail, StringComparison.Ordinal))
        {
            throw new NotSupportedException("Glyph URLs must end in /{fontstack}/{range}.pbf.");
        }

        string prefix = address[..^Tail.Length];
        if (prefix.IndexOfAny(['{', '}', '%', '\\']) >= 0)
        {
            throw new ArgumentException("Glyph URL prefixes cannot contain encoded or unknown template segments.");
        }

        var directory = new Uri(styleUri, prefix + "/");
        policy.Validate(directory);
        cancellationToken.ThrowIfCancellationRequested();
        return new(directory, policy);
    }

    /// <summary>Creates one explicitly selected Unicode range URL with a copied validated font stack.</summary>
    /// <param name="fonts">One to16 unique exact names, at most256 UTF16 units each; order is preserved.</param>
    /// <param name="rangeStart">Unicode256-block start, excluding surrogate blocks.</param>
    /// <returns>A scope-bound request with no acquisition.</returns>
    public MapLibreGlyphRequest CreateRequest(IEnumerable<string> fonts, int rangeStart)
        => Request(FontStack(fonts), rangeStart);

    /// <summary>Plans finite Unicode ranges from explicit strings without expanding UTF16 surrogate halves into requests.</summary>
    /// <param name="fonts">Explicit bounded font stack.</param>
    /// <param name="texts">At most256 strings and65536 total UTF16 units; malformed UTF16 rejects.</param>
    /// <param name="maxRanges">Positive unique range cap at most256 and within policy entry capacity.</param>
    /// <param name="maxRetainedMetadataBytes">Positive returned metadata cap; bounded working set is separately limited by input/range caps.</param>
    /// <param name="cancellationToken">Preparation stop signal.</param>
    /// <returns>All-or-nothing sorted range descriptors; absent characters do not imply present server glyphs.</returns>
    public MapLibreGlyphPlan Plan(IEnumerable<string> fonts, IEnumerable<string> texts, int maxRanges = 128, long maxRetainedMetadataBytes = 1048576, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(texts);
        if (maxRanges <= 0 || maxRanges > 256 || maxRanges > _policy.MaxEntries || maxRetainedMetadataBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxRanges));
        }

        cancellationToken.ThrowIfCancellationRequested();
        string stack = FontStack(fonts);
        var ranges = new SortedSet<int>();
        int textCount = 0;
        int units = 0;
        foreach (string text in texts)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(text);
            if (++textCount > 256 || text.Length > 65536 - units)
            {
                throw new ArgumentException("Glyph text demand capacity exceeded.");
            }

            units += text.Length;
            ReadOnlySpan<char> remaining = text;
            while (!remaining.IsEmpty)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (Rune.DecodeFromUtf16(remaining, out Rune rune, out int consumed) != OperationStatus.Done)
                {
                    throw new ArgumentException("Glyph demand requires valid Unicode scalar text.");
                }

                ranges.Add(rune.Value & ~255);
                if (ranges.Count > maxRanges)
                {
                    throw new ArgumentException("Glyph range demand capacity exceeded.");
                }

                remaining = remaining[consumed..];
            }
        }

        long charge = 4096L + (2L * (stack.Length + _directory.AbsoluteUri.Length + _policy.Identity.Length));
        var requests = new List<MapLibreGlyphRequest>(ranges.Count);
        foreach (int start in ranges)
        {
            cancellationToken.ThrowIfCancellationRequested();
            MapLibreGlyphRequest request = Request(stack, start);
            charge = checked(charge + 1024 + (4L * request.Uri.AbsoluteUri.Length));
            if (charge > maxRetainedMetadataBytes)
            {
                throw new InvalidOperationException("Glyph plan metadata capacity exceeded.");
            }

            requests.Add(request);
        }

        if (charge > maxRetainedMetadataBytes)
        {
            throw new InvalidOperationException("Glyph plan metadata capacity exceeded.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new(requests.ToArray(), charge);
    }

    /// <summary>Connects finite evaluated layer demand to scoped glyph requests under one retained metadata budget.</summary>
    /// <param name="fonts">Explicit bounded font stack; no font discovery or shaping occurs.</param>
    /// <param name="demand">Immutable evaluated text demand; the glyph planner's256-string/65536-unit limits still apply.</param>
    /// <param name="maxRanges">Unique range cap at most256 and within policy entry capacity.</param>
    /// <param name="maxCombinedMetadataBytes">Demand retention plus request metadata; carried into loader and atlas reservations.</param>
    /// <param name="cancellationToken">Checked before planning and publication.</param>
    /// <returns>Complete sorted scope-bound plan, with conservative demand retention charges but no demand object reference.</returns>
    public MapLibreGlyphPlan PlanDemand(IEnumerable<string> fonts, MapLibreTextDemand demand, int maxRanges = 128, long maxCombinedMetadataBytes = 8 * 1024 * 1024, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(demand);
        cancellationToken.ThrowIfCancellationRequested();
        if (maxCombinedMetadataBytes <= demand.RetainedBytes)
        {
            throw new InvalidOperationException("Text demand and glyph plan metadata reservation exceeded.");
        }

        MapLibreGlyphPlan plan = Plan(fonts, demand.Texts, maxRanges, maxCombinedMetadataBytes - demand.RetainedBytes, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return new(plan.Requests.ToArray(), checked(plan.RetainedMetadataBytes + demand.RetainedBytes));
    }

    /// <summary>Plans scoped glyph ranges from explicitly source-bound eligible text without fetching or shaping.</summary>
    /// <param name="layerJson">Bounded symbol layer with source and source-layer identity.</param>
    /// <param name="sourceId">Identity of the decoded vector source.</param>
    /// <param name="layers">Finite decoded layers, selected ordinally.</param>
    /// <param name="zooms">Explicit finite zoom samples.</param>
    /// <param name="fonts">Explicit glyph font stack.</param>
    /// <param name="maxLayers">Layer enumeration cap including unrelated layers.</param>
    /// <param name="maxEvaluations">Demand evaluation cap.</param>
    /// <param name="maxNodeEvaluations">Demand expression execution cap.</param>
    /// <param name="maxPreparationBytes">Demand scratch and string-work cap.</param>
    /// <param name="maxRanges">Unique glyph range cap.</param>
    /// <param name="maxCombinedMetadataBytes">Combined retained demand and request metadata cap.</param>
    /// <param name="cancellationToken">Checked throughout selection and planning.</param>
    /// <returns>Complete scoped plan without retaining input layers.</returns>
    public MapLibreGlyphPlan PlanSourceLayer(string layerJson, string sourceId, IEnumerable<MapTileLayer> layers, IEnumerable<double> zooms, IEnumerable<string> fonts, int maxLayers = 4096, int maxEvaluations = 8192, int maxNodeEvaluations = 1048576, long maxPreparationBytes = 8 * 1024 * 1024, int maxRanges = 128, long maxCombinedMetadataBytes = 8 * 1024 * 1024, CancellationToken cancellationToken = default)
    {
        var demand = MapLibreTextDemand.CollectSourceLayers(layerJson, sourceId, layers, zooms, maxLayers, maxEvaluations, maxNodeEvaluations, maxPreparationBytes, cancellationToken);
        return PlanDemand(fonts, demand, maxRanges, maxCombinedMetadataBytes, cancellationToken);
    }

    internal void ValidatePolicy(HttpMvtPolicy policy)
    {
        _policy.Validate(_directory);
        policy.Validate(_directory);
    }

    private static string FontStack(IEnumerable<string> fonts)
    {
        ArgumentNullException.ThrowIfNull(fonts);
        var names = new List<string>();
        var unique = new HashSet<string>(StringComparer.Ordinal);
        foreach (string name in fonts)
        {
            if (names.Count == 16 || string.IsNullOrWhiteSpace(name) || name.Length > 256 || name != name.Trim() || name is "." or ".." || name.IndexOfAny([',', '/', '\\', '?', '#', '%', '{', '}']) >= 0 || name.Any(char.IsControl) || !unique.Add(name))
            {
                throw new ArgumentException("Invalid, duplicate or oversized glyph font identity.");
            }

            ReadOnlySpan<char> remaining = name;
            while (!remaining.IsEmpty)
            {
                if (Rune.DecodeFromUtf16(remaining, out _, out int consumed) != OperationStatus.Done)
                {
                    throw new ArgumentException("Font identities require valid Unicode.");
                }

                remaining = remaining[consumed..];
            }

            names.Add(name);
        }

        if (names.Count == 0)
        {
            throw new ArgumentException("A glyph font stack is required.");
        }

        return string.Join(',', names);
    }

    private MapLibreGlyphRequest Request(string stack, int start)
    {
        if (start < 0 || start > 0x10ff00 || start % 256 != 0 || start is >= 0xd800 and <= 0xdf00)
        {
            throw new ArgumentOutOfRangeException(nameof(start));
        }

        string address = _directory.AbsoluteUri + Uri.EscapeDataString(stack) + "/" + start.ToString(CultureInfo.InvariantCulture) + "-" + (start + 255).ToString(CultureInfo.InvariantCulture) + ".pbf";
        if (address.Length > 2048)
        {
            throw new ArgumentException("Expanded glyph URI capacity exceeded.");
        }

        return new(this, stack, start, new Uri(address));
    }
}
