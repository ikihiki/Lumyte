using Lumyte.Graphics.Text;

namespace Lumyte.Maps;

/// <summary>Finite immutable text demand from explicitly selected features/zoom samples, never retained by recording.</summary>
public sealed class MapLibreTextDemand
{
    private MapLibreTextDemand(string[] texts, int evaluations, int nodeEvaluations, int stringCharacters, long retainedBytes)
    {
        Texts = Array.AsReadOnly(texts);
        Evaluations = evaluations;
        NodeEvaluations = nodeEvaluations;
        RetainedBytes = retainedBytes;
        StringCharacters = stringCharacters;
        PeakPreparationBytes = retainedBytes + 65536 + (2L * stringCharacters);
    }

    /// <summary>Gets ordinal-sorted unique nonblank exact lookup strings; feature/selector/zoom inputs are not retained.</summary>
    public IReadOnlyList<string> Texts { get; }

    /// <summary>Gets completed feature/zoom selector evaluations including duplicate or blank results.</summary>
    public int Evaluations { get; }

    /// <summary>Gets total charged expression nodes across the entire preparation, not only the final evaluation.</summary>
    public int NodeEvaluations { get; }

    /// <summary>Gets charged string results across all expression nodes/evaluations, including duplicate/intermediate values.</summary>
    public int StringCharacters { get; }

    /// <summary>Gets conservative result string/container retention, excluding source features or future shaping.</summary>
    public long RetainedBytes { get; }

    /// <summary>Gets result retention, charged cumulative UTF16 work and65536 logical preparation scratch; not a CLR RSS guarantee.</summary>
    public long PeakPreparationBytes { get; }

    /// <summary>Evaluates finite host-selected feature demand atomically without shaping, fetching, caching or GPU work.</summary>
    /// <param name="selector">Use CompileTextField to share token/transform semantics with style import.</param>
    /// <param name="features">Finite already-selected source features; this API does not apply style filters or source selection.</param>
    /// <param name="zooms">One to32 enumerated finite samples in[0,22]; duplicate samples evaluate once.</param>
    /// <param name="maxEvaluations">Whole-plan feature/zoom evaluation count from1 to65536.</param>
    /// <param name="maxNodeEvaluations">Whole-plan node execution cap from1 to16777216, with8192 per evaluation.</param>
    /// <param name="maxPreparationBytes">Cumulative string work/retention/container charges plus fixed scratch allowance.</param>
    /// <param name="cancellationToken">Checked throughout bounded snapshot/evaluation/publication loops.</param>
    /// <returns>One complete immutable demand; no partial result or callback invocation on failure.</returns>
    public static MapLibreTextDemand Collect(MapStyleExpression selector, IEnumerable<MapTileFeature> features, IEnumerable<double> zooms, int maxEvaluations = 8192, int maxNodeEvaluations = 1048576, long maxPreparationBytes = 8 * 1024 * 1024, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selector);
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(zooms);
        if (maxEvaluations is < 1 or > 65536 || maxNodeEvaluations is < 1 or > 16777216 || maxPreparationBytes <= 0 || selector.HasImageExpressions)
        {
            throw new ArgumentException("Text demand requires bounded pure string policies, not image availability.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        long bytes = 4096;
        Check(bytes, 0, maxPreparationBytes);
        var samples = new HashSet<double>();
        int inputs = 0;
        foreach (double zoom in zooms)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (++inputs > 32 || !double.IsFinite(zoom) || zoom is < 0 or > 22)
            {
                throw new ArgumentException("Text demand zoom samples exceed capacity.");
            }

            samples.Add(zoom);
        }

        if (samples.Count == 0)
        {
            throw new ArgumentException("Text demand requires an explicit zoom sample.");
        }

        double[] orderedSamples = samples.Order().ToArray();
        var texts = new HashSet<string>(StringComparer.Ordinal);
        int evaluations = 0;
        int remaining = maxNodeEvaluations;
        long characters = 0;
        int stringWork = 0;
        foreach (MapTileFeature feature in features)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(feature);
            foreach (double zoom in orderedSamples)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (evaluations == maxEvaluations)
                {
                    throw new InvalidOperationException("Text demand feature/zoom evaluation capacity exceeded.");
                }

                evaluations++;
                long available = maxPreparationBytes - bytes - 65536 - (2L * stringWork);
                int allowance = (int)Math.Clamp(available / 2, 0, 16777216 - stringWork);
                int strings = allowance;
                object? selected = selector.EvaluatePreparation(feature, zoom, ref remaining, ref strings);
                stringWork += allowance - strings;
                if (selected is not string text)
                {
                    throw new InvalidOperationException("Text field must produce a string before shaping.");
                }

                if (string.IsNullOrWhiteSpace(text) || texts.Contains(text))
                {
                    continue;
                }

                characters += text.Length;
                if (texts.Count == 4096 || characters > 1048576)
                {
                    throw new InvalidOperationException("Text demand unique string capacity exceeded.");
                }

                bytes = checked(bytes + 512 + (4L * text.Length));
                Check(bytes, stringWork, maxPreparationBytes);
                texts.Add(text);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new(texts.Order(StringComparer.Ordinal).ToArray(), evaluations, maxNodeEvaluations - remaining, stringWork, bytes);
    }

    /// <summary>Collects eligible text from named layers belonging to one explicitly bound vector source.</summary>
    /// <param name="layerJson">Symbol layer with explicit source and source-layer names.</param>
    /// <param name="sourceId">Identity of the source supplying the layers, compared ordinally.</param>
    /// <param name="layers">Finite decoded tile layers; unrelated feature arrays are never evaluated.</param>
    /// <param name="zooms">Explicit finite zoom samples.</param>
    /// <param name="maxLayers">Whole-plan layer enumeration limit, including unrelated layers.</param>
    /// <param name="maxEvaluations">Whole-plan selected feature/zoom evaluation limit.</param>
    /// <param name="maxNodeEvaluations">Whole-plan expression execution limit.</param>
    /// <param name="maxPreparationBytes">Whole-plan demand work and retention limit.</param>
    /// <param name="cancellationToken">Checked before compilation and while enumerating layers and features.</param>
    /// <returns>Complete immutable demand; no source content is retained.</returns>
    public static MapLibreTextDemand CollectSourceLayers(string layerJson, string sourceId, IEnumerable<MapTileLayer> layers, IEnumerable<double> zooms, int maxLayers = 4096, int maxEvaluations = 8192, int maxNodeEvaluations = 1048576, long maxPreparationBytes = 8 * 1024 * 1024, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceId);
        ArgumentNullException.ThrowIfNull(layers);
        if (maxLayers is < 1 or > 65536)
        {
            throw new ArgumentOutOfRangeException(nameof(maxLayers));
        }

        MapStyleExpression selector = MapLibreStyle.CompileEligibleTextLayerField(layerJson);
        using var document = System.Text.Json.JsonDocument.Parse(layerJson);
        System.Text.Json.JsonElement root = document.RootElement;
        if (!root.TryGetProperty("source", out System.Text.Json.JsonElement source) || source.ValueKind != System.Text.Json.JsonValueKind.String ||
            !string.Equals(source.GetString(), sourceId, StringComparison.Ordinal) ||
            !root.TryGetProperty("source-layer", out System.Text.Json.JsonElement name) || name.ValueKind != System.Text.Json.JsonValueKind.String ||
            string.IsNullOrWhiteSpace(name.GetString()))
        {
            throw new ArgumentException("Text source binding requires matching source and nonblank source-layer.", nameof(layerJson));
        }

        string selected = name.GetString()!;
        return Collect(selector, SelectedFeatures(), zooms, maxEvaluations, maxNodeEvaluations, maxPreparationBytes, cancellationToken);

        IEnumerable<MapTileFeature> SelectedFeatures()
        {
            int count = 0;
            foreach (MapTileLayer layer in layers)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ArgumentNullException.ThrowIfNull(layer);
                if (++count > maxLayers)
                {
                    throw new InvalidOperationException("Text source layer enumeration capacity exceeded.");
                }

                if (!string.Equals(layer.Name, selected, StringComparison.Ordinal))
                {
                    continue;
                }

                if (layer.Features.IsDefault)
                {
                    throw new ArgumentException("Selected source layer requires initialized features.", nameof(layers));
                }

                foreach (MapTileFeature feature in layer.Features)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    yield return feature;
                }
            }
        }
    }

    /// <summary>Collects a symbol layer's finite text demand using the importer's typography, token and transform rules.</summary>
    /// <param name="layerJson">One bounded symbol layer with supported static typography.</param>
    /// <param name="features">Host-selected features; source selection and filters remain the caller's responsibility.</param>
    /// <param name="zooms">Explicit finite zoom samples.</param>
    /// <param name="maxEvaluations">Whole-plan feature/zoom evaluation cap.</param>
    /// <param name="maxNodeEvaluations">Whole-plan expression execution cap.</param>
    /// <param name="maxPreparationBytes">Demand string work and retention reservation, excluding compilation.</param>
    /// <param name="cancellationToken">Checked before compilation and throughout collection.</param>
    /// <param name="applyLayerEligibility">Opt in to bounded modern/legacy-existence filters, zoom bounds and camera visibility; source selection remains host-owned.</param>
    /// <returns>Complete immutable demand without retaining the layer, selector or features.</returns>
    public static MapLibreTextDemand CollectLayer(string layerJson, IEnumerable<MapTileFeature> features, IEnumerable<double> zooms, int maxEvaluations = 8192, int maxNodeEvaluations = 1048576, long maxPreparationBytes = 8 * 1024 * 1024, CancellationToken cancellationToken = default, bool applyLayerEligibility = false)
    {
        cancellationToken.ThrowIfCancellationRequested();
        MapStyleExpression selector = applyLayerEligibility ? MapLibreStyle.CompileEligibleTextLayerField(layerJson) : MapLibreStyle.CompileTextLayerField(layerJson);
        return Collect(selector, features, zooms, maxEvaluations, maxNodeEvaluations, maxPreparationBytes, cancellationToken);
    }

    /// <summary>Collects and shapes finite layer demand using the same static typography contract as import.</summary>
    /// <param name="layerJson">One bounded symbol layer; source/filter selection remains host-owned.</param>
    /// <param name="features">Already-selected source features, enumerated once before shaping.</param>
    /// <param name="zooms">Explicit finite demand samples.</param>
    /// <param name="fonts">Explicit registered font stack matching the eventual import contract.</param>
    /// <param name="prepare">Borrowed shaping backend, invoked only after complete demand validation.</param>
    /// <param name="size">Explicit shaping size matching the eventual import contract.</param>
    /// <param name="maxEvaluations">Whole-plan demand evaluation cap.</param>
    /// <param name="maxNodeEvaluations">Whole-plan expression node cap.</param>
    /// <param name="maxPreparationBytes">Demand preparation and scratch cap.</param>
    /// <param name="maxCombinedBytes">Demand retention and catalog snapshot cap.</param>
    /// <param name="cancellationToken">Checked before compilation, evaluation and backend calls.</param>
    /// <param name="applyLayerEligibility">Opt in to bounded modern/legacy-existence filters, zoom bounds and camera visibility; source selection remains host-owned.</param>
    /// <returns>An independent immutable catalog; failures never publish a partial catalog.</returns>
    public static MapLibreTextCatalog PrepareLayerCatalog(string layerJson, IEnumerable<MapTileFeature> features, IEnumerable<double> zooms, IReadOnlyList<string> fonts, Func<string, IReadOnlyList<string>, float, MapLibreTextLayoutOptions, CancellationToken, TextLayout2D> prepare, float size = 16, int maxEvaluations = 8192, int maxNodeEvaluations = 1048576, long maxPreparationBytes = 8 * 1024 * 1024, long maxCombinedBytes = 64 * 1024 * 1024, CancellationToken cancellationToken = default, bool applyLayerEligibility = false)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(prepare);
        MapLibreTextLayoutOptions options = MapLibreStyle.ReadTextLayoutOptions(layerJson);
        var metadata = new MapLibreTextCatalog(new Dictionary<string, TextLayout2D>(), fonts, size, options);
        if (maxCombinedBytes <= 0 || !float.IsFinite(options.MaxWidth * size) ||
            !float.IsFinite(options.LineHeight * size) || !float.IsFinite(options.LetterSpacing * size))
        {
            throw new ArgumentException("Text preparation metadata or combined reservation exceeds bounds.");
        }

        MapLibreTextDemand demand = CollectLayer(layerJson, features, zooms, maxEvaluations, maxNodeEvaluations, maxPreparationBytes, cancellationToken, applyLayerEligibility);
        return demand.PrepareCatalog(metadata.Fonts, prepare, size, options, maxCombinedBytes, cancellationToken);
    }

    /// <summary>Collects source-bound eligible layer demand and shapes only after complete selection succeeds.</summary>
    /// <param name="layerJson">One bounded symbol layer; source/filter selection remains host-owned.</param>
    /// <param name="sourceId">Explicit bound vector source identity.</param>
    /// <param name="layers">Finite decoded layers selected ordinally before shaping.</param>
    /// <param name="zooms">Explicit finite demand samples.</param>
    /// <param name="fonts">Explicit registered font stack matching the eventual import contract.</param>
    /// <param name="prepare">Borrowed shaping backend, invoked only after complete demand validation.</param>
    /// <param name="size">Explicit shaping size matching the eventual import contract.</param>
    /// <param name="maxEvaluations">Whole-plan demand evaluation cap.</param>
    /// <param name="maxNodeEvaluations">Whole-plan expression node cap.</param>
    /// <param name="maxPreparationBytes">Demand preparation and scratch cap.</param>
    /// <param name="maxCombinedBytes">Demand retention and catalog snapshot cap.</param>
    /// <param name="cancellationToken">Checked before compilation, evaluation and backend calls.</param>
    /// <param name="maxLayers">Whole-plan layer enumeration capacity, including unrelated layers.</param>
    /// <returns>An independent immutable catalog; failures never publish a partial catalog.</returns>
    public static MapLibreTextCatalog PrepareSourceLayerCatalog(string layerJson, string sourceId, IEnumerable<MapTileLayer> layers, IEnumerable<double> zooms, IReadOnlyList<string> fonts, Func<string, IReadOnlyList<string>, float, MapLibreTextLayoutOptions, CancellationToken, TextLayout2D> prepare, float size = 16, int maxEvaluations = 8192, int maxNodeEvaluations = 1048576, long maxPreparationBytes = 8 * 1024 * 1024, long maxCombinedBytes = 64 * 1024 * 1024, CancellationToken cancellationToken = default, int maxLayers = 4096)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(prepare);
        MapLibreTextLayoutOptions options = MapLibreStyle.ReadTextLayoutOptions(layerJson);
        var metadata = new MapLibreTextCatalog(new Dictionary<string, TextLayout2D>(), fonts, size, options);
        if (maxCombinedBytes <= 0 || !float.IsFinite(options.MaxWidth * size) ||
            !float.IsFinite(options.LineHeight * size) || !float.IsFinite(options.LetterSpacing * size))
        {
            throw new ArgumentException("Text preparation metadata or combined reservation exceeds bounds.");
        }

        MapLibreTextDemand demand = CollectSourceLayers(layerJson, sourceId, layers, zooms, maxLayers, maxEvaluations, maxNodeEvaluations, maxPreparationBytes, cancellationToken);
        return demand.PrepareCatalog(metadata.Fonts, prepare, size, options, maxCombinedBytes, cancellationToken);
    }

    /// <summary>Collects a layer's finite text demand and prepares owned CPU fields using importer typography.</summary>
    /// <param name="layerJson">Bounded symbol layer with static typography; source/filter selection is host-owned.</param>
    /// <param name="features">Already-selected finite features.</param>
    /// <param name="zooms">Explicit finite zoom samples.</param>
    /// <param name="fonts">Explicit font contract matching eventual import.</param>
    /// <param name="prepare">Cancellation-aware outline backend, never retained.</param>
    /// <param name="atlasOptions">Owned field generation capacities.</param>
    /// <param name="size">Shaping em size.</param>
    /// <param name="maxOutlineBytes">Reserved outline capacity.</param>
    /// <param name="maxCombinedBytes">Demand and overlapping outline/atlas capacities.</param>
    /// <param name="cancellationToken">Checked before compilation and throughout preparation.</param>
    /// <param name="maxEvaluations">Whole-plan demand evaluation capacity.</param>
    /// <param name="maxNodeEvaluations">Whole-plan demand expression execution capacity.</param>
    /// <param name="maxPreparationBytes">Demand work and retention reservation inside the combined capacity.</param>
    /// <param name="applyLayerEligibility">Opt in to bounded modern/legacy-existence filters, zoom bounds and camera visibility; source selection remains host-owned.</param>
    /// <returns>One complete CPU atlas; no partial result on failure.</returns>
    public static MapLibreTextDistanceAtlas PrepareLayerDistanceAtlas(string layerJson, IEnumerable<MapTileFeature> features, IEnumerable<double> zooms, IReadOnlyList<string> fonts, Func<string, IReadOnlyList<string>, float, MapLibreTextLayoutOptions, CancellationToken, TextLayout2D> prepare, MapTextDistanceAtlasOptions atlasOptions, float size = 16, long maxOutlineBytes = 64 * 1024 * 1024, long maxCombinedBytes = 160 * 1024 * 1024, CancellationToken cancellationToken = default, int maxEvaluations = 8192, int maxNodeEvaluations = 1048576, long maxPreparationBytes = 8 * 1024 * 1024, bool applyLayerEligibility = false)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(prepare);
        ArgumentNullException.ThrowIfNull(atlasOptions);
        MapLibreTextLayoutOptions options = MapLibreStyle.ReadTextLayoutOptions(layerJson);
        var metadata = new MapLibreTextCatalog(new Dictionary<string, TextLayout2D>(), fonts, size, options);
        if (maxOutlineBytes <= 0 || maxCombinedBytes <= maxOutlineBytes || maxPreparationBytes <= 0 ||
            maxPreparationBytes > maxCombinedBytes ||
            atlasOptions.MaxPreparationBytes > maxCombinedBytes - maxOutlineBytes ||
            !float.IsFinite(options.MaxWidth * size) || !float.IsFinite(options.LineHeight * size) ||
            !float.IsFinite(options.LetterSpacing * size))
        {
            throw new InvalidOperationException("Layer text and atlas preparation reservation exceeded.");
        }

        MapLibreTextDemand demand = CollectLayer(layerJson, features, zooms, maxEvaluations, maxNodeEvaluations, maxPreparationBytes, cancellationToken, applyLayerEligibility);
        return demand.PrepareDistanceAtlas(metadata.Fonts, prepare, atlasOptions, size, options, maxOutlineBytes, maxCombinedBytes, cancellationToken);
    }

    /// <summary>Collects source-bound eligible text demand and prepares owned CPU fields using importer typography.</summary>
    /// <param name="layerJson">Bounded symbol layer with static typography; source/filter selection is host-owned.</param>
    /// <param name="sourceId">Explicit bound vector source identity.</param>
    /// <param name="layers">Finite decoded layers selected ordinally before shaping.</param>
    /// <param name="zooms">Explicit finite zoom samples.</param>
    /// <param name="fonts">Explicit font contract matching eventual import.</param>
    /// <param name="prepare">Cancellation-aware outline backend, never retained.</param>
    /// <param name="atlasOptions">Owned field generation capacities.</param>
    /// <param name="size">Shaping em size.</param>
    /// <param name="maxOutlineBytes">Reserved outline capacity.</param>
    /// <param name="maxCombinedBytes">Demand and overlapping outline/atlas capacities.</param>
    /// <param name="cancellationToken">Checked before compilation and throughout preparation.</param>
    /// <param name="maxEvaluations">Whole-plan demand evaluation capacity.</param>
    /// <param name="maxNodeEvaluations">Whole-plan demand expression execution capacity.</param>
    /// <param name="maxPreparationBytes">Demand work and retention reservation inside the combined capacity.</param>
    /// <param name="maxLayers">Whole-plan layer enumeration limit including unrelated layers.</param>
    /// <returns>One complete CPU atlas; no partial result on failure.</returns>
    public static MapLibreTextDistanceAtlas PrepareSourceLayerDistanceAtlas(string layerJson, string sourceId, IEnumerable<MapTileLayer> layers, IEnumerable<double> zooms, IReadOnlyList<string> fonts, Func<string, IReadOnlyList<string>, float, MapLibreTextLayoutOptions, CancellationToken, TextLayout2D> prepare, MapTextDistanceAtlasOptions atlasOptions, float size = 16, long maxOutlineBytes = 64 * 1024 * 1024, long maxCombinedBytes = 160 * 1024 * 1024, CancellationToken cancellationToken = default, int maxEvaluations = 8192, int maxNodeEvaluations = 1048576, long maxPreparationBytes = 8 * 1024 * 1024, int maxLayers = 4096)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(prepare);
        ArgumentNullException.ThrowIfNull(atlasOptions);
        MapLibreTextLayoutOptions options = MapLibreStyle.ReadTextLayoutOptions(layerJson);
        var metadata = new MapLibreTextCatalog(new Dictionary<string, TextLayout2D>(), fonts, size, options);
        if (maxOutlineBytes <= 0 || maxCombinedBytes <= maxOutlineBytes || maxPreparationBytes <= 0 ||
            maxPreparationBytes > maxCombinedBytes ||
            atlasOptions.MaxPreparationBytes > maxCombinedBytes - maxOutlineBytes ||
            !float.IsFinite(options.MaxWidth * size) || !float.IsFinite(options.LineHeight * size) ||
            !float.IsFinite(options.LetterSpacing * size))
        {
            throw new InvalidOperationException("Layer text and atlas preparation reservation exceeded.");
        }

        MapLibreTextDemand demand = CollectSourceLayers(layerJson, sourceId, layers, zooms, maxLayers, maxEvaluations, maxNodeEvaluations, maxPreparationBytes, cancellationToken);
        return demand.PrepareDistanceAtlas(metadata.Fonts, prepare, atlasOptions, size, options, maxOutlineBytes, maxCombinedBytes, cancellationToken);
    }

    /// <summary>Shapes the complete finite demand outside Record under a budget shared with retained demand metadata.</summary>
    /// <param name="fonts">Explicit registered font stack; no font discovery or fetching.</param>
    /// <param name="prepare">Borrowed backend honoring typography and cancellation, not retained after preparation.</param>
    /// <param name="size">Logical preparation em size.</param>
    /// <param name="layoutOptions">Explicit wrapping/spacing/justification contract.</param>
    /// <param name="maxCombinedBytes">Demand retention plus the existing cumulative catalog snapshot reservation.</param>
    /// <param name="cancellationToken">Checked before/during/after bounded backend calls.</param>
    /// <returns>An independent immutable catalog; no ownership transfer from the backend.</returns>
    public MapLibreTextCatalog PrepareCatalog(IReadOnlyList<string> fonts, Func<string, IReadOnlyList<string>, float, MapLibreTextLayoutOptions, CancellationToken, TextLayout2D> prepare, float size = 16, MapLibreTextLayoutOptions? layoutOptions = null, long maxCombinedBytes = 64 * 1024 * 1024, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (maxCombinedBytes <= RetainedBytes)
        {
            throw new InvalidOperationException("Text demand and catalog combined reservation exceeded.");
        }

        return MapLibreTextCatalog.Prepare(Texts, fonts, prepare, size, layoutOptions, maxCombinedBytes - RetainedBytes, cancellationToken);
    }

    /// <summary>Shapes finite demand and generates owned CPU distance fields outside recording under one admission limit.</summary>
    /// <param name="fonts">Explicit registered font contract.</param>
    /// <param name="prepare">Cancellation-aware outline shaping backend; never retained.</param>
    /// <param name="atlasOptions">Bounded owned distance-field generator settings.</param>
    /// <param name="size">Logical shaping size.</param>
    /// <param name="layoutOptions">Exact static typography contract.</param>
    /// <param name="maxOutlineBytes">Reserved outline snapshot capacity while atlas generation runs.</param>
    /// <param name="maxCombinedBytes">Demand retention plus both reserved preparation capacities; excludes GPU storage.</param>
    /// <param name="cancellationToken">Checked before admission, shaping and field generation.</param>
    /// <returns>An immutable CPU atlas retaining neither source outlines nor backend; failures return no partial result.</returns>
    public MapLibreTextDistanceAtlas PrepareDistanceAtlas(IReadOnlyList<string> fonts, Func<string, IReadOnlyList<string>, float, MapLibreTextLayoutOptions, CancellationToken, TextLayout2D> prepare, MapTextDistanceAtlasOptions atlasOptions, float size = 16, MapLibreTextLayoutOptions? layoutOptions = null, long maxOutlineBytes = 64 * 1024 * 1024, long maxCombinedBytes = 160 * 1024 * 1024, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(atlasOptions);
        ArgumentNullException.ThrowIfNull(prepare);
        if (maxOutlineBytes <= 0 || maxCombinedBytes <= RetainedBytes ||
            maxOutlineBytes > maxCombinedBytes - RetainedBytes ||
            atlasOptions.MaxPreparationBytes > maxCombinedBytes - RetainedBytes - maxOutlineBytes)
        {
            throw new InvalidOperationException("Text demand, outlines and distance atlas combined reservation exceeded.");
        }

        var catalog = MapLibreTextCatalog.Prepare(Texts, fonts, prepare, size, layoutOptions, maxOutlineBytes, cancellationToken);
        return MapLibreTextDistanceAtlas.Prepare(catalog, atlasOptions, cancellationToken);
    }

    private static void Check(long retained, int stringWork, long limit)
    {
        if (retained > limit - 65536 - (2L * stringWork))
        {
            throw new InvalidOperationException("Text demand metadata/scratch preparation reservation exceeded.");
        }
    }
}
