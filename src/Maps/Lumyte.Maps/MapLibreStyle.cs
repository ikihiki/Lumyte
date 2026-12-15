using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Maps;

/// <summary>Imports the single-vector-source 2D subset of MapLibre Style Specification v8.</summary>
public static class MapLibreStyle
{
    /// <summary>Parses a style without fetching sources, sprites, glyphs or other network resources.</summary>
    /// <param name="json">Style JSON, limited to 4 MiB of characters and depth 32.</param>
    /// <param name="schemaId">Application-owned MVT schema matching the selected source.</param>
    /// <param name="version">Application-owned immutable style revision.</param>
    /// <param name="sourceId">Vector source to bind to the session's tile set.</param>
    /// <returns>An immutable style with the document's painter order.</returns>
    /// <exception cref="NotSupportedException">A visible layer uses an unsupported feature.</exception>
    public static MapStyle Parse(string json, string schemaId, string version, string sourceId)
        => Parse(json, schemaId, version, sourceId, null);

    /// <summary>Parses a style using application-prepared immutable vector icon snapshots.</summary>
    /// <param name="json">Bounded style JSON.</param>
    /// <param name="schemaId">Application-owned MVT schema.</param>
    /// <param name="version">Immutable style revision.</param>
    /// <param name="sourceId">Bound vector source.</param>
    /// <param name="icons">Up to 4096 named vector snapshots, prepared outside recording; no sprite fetching occurs.</param>
    /// <returns>An immutable style independent of the supplied dictionary.</returns>
    public static MapStyle Parse(string json, string schemaId, string version, string sourceId, IReadOnlyDictionary<string, TextLayout2D>? icons)
        => Parse(json, schemaId, version, sourceId, icons, null);

    /// <summary>Parses prepared point icons or application-shaped text without loading fonts or sprites.</summary>
    /// <param name="json">Bounded style JSON.</param>
    /// <param name="schemaId">Application MVT schema.</param>
    /// <param name="version">Immutable style revision.</param>
    /// <param name="sourceId">Bound vector source.</param>
    /// <param name="icons">Optional prepared vector icon catalog.</param>
    /// <param name="texts">Optional per-style-layer shaped text catalogs, keyed by layer id.</param>
    /// <returns>An immutable style with bounded prepared resource references.</returns>
    public static MapStyle Parse(string json, string schemaId, string version, string sourceId, IReadOnlyDictionary<string, TextLayout2D>? icons, IReadOnlyDictionary<string, MapLibreTextCatalog>? texts)
        => ParseCore(json, schemaId, version, sourceId, icons, texts, null);

    /// <summary>Parses point raster icons borrowing all atlas resources through final consuming GPU completion.</summary>
    /// <param name="json">Bounded style document.</param>
    /// <param name="schemaId">Application MVT schema.</param>
    /// <param name="version">Immutable style version.</param>
    /// <param name="sourceId">Selected vector source.</param>
    /// <param name="rasters">Copied prepared color or explicit-profile alpha-SDF catalog; owners remain application-owned.</param>
    /// <param name="texts">Optional prepared text for paired icon/text placement.</param>
    /// <returns>Immutable style with explicit borrowed image resources, no upload or acquisition inside Record.</returns>
    public static MapStyle ParseWithRasterIcons(string json, string schemaId, string version, string sourceId, IReadOnlyDictionary<string, MapPreparedSprite> rasters, IReadOnlyDictionary<string, MapLibreTextCatalog>? texts = null)
    {
        ArgumentNullException.ThrowIfNull(rasters);
        return ParseCore(json, schemaId, version, sourceId, null, texts, rasters);
    }

    /// <summary>Compiles the same plain text-field token/transform policy used by imported prepared text layers.</summary>
    /// <param name="fieldJson">A bounded JSON string or supported string expression, not a complete layer.</param>
    /// <param name="transform">Literal none, uppercase or lowercase.</param>
    /// <returns>A pure bounded selector suitable for finite demand preparation outside Record.</returns>
    public static MapStyleExpression CompileTextField(string fieldJson, string transform = "none")
    {
        ArgumentNullException.ThrowIfNull(fieldJson);
        if (fieldJson.Length > 65536)
        {
            throw new ArgumentException("Text field exceeds expression capacity.", nameof(fieldJson));
        }

        using var document = JsonDocument.Parse(fieldJson, new JsonDocumentOptions { MaxDepth = 32 });
        JsonElement field = document.RootElement;
        JsonNode node = field.ValueKind == JsonValueKind.String ? TextTokens(field.GetString()!) : JsonNode.Parse(field.GetRawText())!;
        node = transform switch
        {
            "none" => node,
            "uppercase" => new JsonArray("upcase", node),
            "lowercase" => new JsonArray("downcase", node),
            _ => throw new NotSupportedException("Unsupported text-transform."),
        };
        return MapStyleExpression.Parse(node.ToJsonString());
    }

    /// <summary>Imports native layers explicitly bound to prepared GeoJSON lineMetrics data, not generic MVT.</summary>
    /// <param name="json">Privately normalized layer document after host source validation.</param>
    /// <param name="version">Immutable style version.</param>
    /// <param name="sourceId">Selected prepared source.</param>
    /// <returns>A source-metric schema-bound style; source metrics are validated before every Record.</returns>
    public static MapStyle ParsePreparedGeoJsonLineMetrics(string json, string version, string sourceId)
        => ParsePreparedGeoJsonLineMetrics(json, version, sourceId, null);

    /// <summary>Imports validated source-metric layers with explicitly borrowed prepared image resources.</summary>
    /// <param name="json">Privately normalized document after bounded host source validation.</param>
    /// <param name="version">Host revision including prepared resource policy identity.</param>
    /// <param name="sourceId">Selected prepared source.</param>
    /// <param name="rasters">Optional bounded prepared catalog; owners remain live through consuming GPU completion.</param>
    /// <returns>An immutable source-metric style without fetching or uploading resources.</returns>
    public static MapStyle ParsePreparedGeoJsonLineMetrics(string json, string version, string sourceId, IReadOnlyDictionary<string, MapPreparedSprite>? rasters)
        => ParseCore(json, MapLineMetrics.PreparedGeoJsonSchemaId, version, sourceId, null, null, rasters, true);

    /// <summary>Reads the exact static typography contract before application-owned text shaping.</summary>
    /// <param name="layerJson">One symbol layer object, bounded to 64 KiB and depth 32.</param>
    /// <returns>Copied wrapping, spacing and concrete alignment metadata; no JSON storage is retained.</returns>
    /// <remarks>Dynamic typography and variable-anchor auto justification remain unsupported. This performs no shaping or resource acquisition.</remarks>
    public static MapLibreTextLayoutOptions ReadTextLayoutOptions(string layerJson)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(layerJson);
        if (layerJson.Length > 65536)
        {
            throw new ArgumentException("Text preparation layer exceeds 64 KiB.", nameof(layerJson));
        }

        using var document = JsonDocument.Parse(layerJson, new JsonDocumentOptions { MaxDepth = 32 });
        JsonElement layer = document.RootElement;
        if (layer.ValueKind != JsonValueKind.Object || String(layer, "type", string.Empty) != "symbol" ||
            !layer.TryGetProperty("layout", out JsonElement layout) || layout.ValueKind != JsonValueKind.Object ||
            !layout.TryGetProperty("text-field", out _))
        {
            throw new NotSupportedException("Text preparation requires a symbol layer with a text layout.");
        }

        return TextLayoutOptions(layout);
    }

    /// <summary>Compiles text demand from a single layer using the importer token and transform rules.</summary>
    /// <param name="layerJson">One bounded symbol layer with static supported typography.</param>
    /// <returns>A pure selector; apply source selection and filters before collecting finite demand.</returns>
    /// <remarks>No features, JSON document, shaping backend or resource owners are retained.</remarks>
    public static MapStyleExpression CompileTextLayerField(string layerJson)
    {
        _ = ReadTextLayoutOptions(layerJson);
        using var document = JsonDocument.Parse(layerJson, new JsonDocumentOptions { MaxDepth = 32 });
        JsonElement layout = document.RootElement.GetProperty("layout");
        return MapStyleExpression.Parse(TextFieldNode(layout).ToJsonString());
    }

    /// <summary>Compiles finite text demand with modern filter, visibility and half-open zoom eligibility.</summary>
    /// <param name="layerJson">One bounded symbol layer; source selection remains host-owned. Legacy filters reject.</param>
    /// <returns>A bounded lazy selector returning an empty string for ineligible features.</returns>
    public static MapStyleExpression CompileEligibleTextLayerField(string layerJson)
    {
        _ = CompileTextLayerField(layerJson);
        using var document = JsonDocument.Parse(layerJson, new JsonDocumentOptions { MaxDepth = 32 });
        JsonElement layer = document.RootElement;
        JsonElement layout = layer.GetProperty("layout");
        JsonNode field = TextFieldNode(layout);
        double min = Number(layer, "minzoom", 0);
        double max = Number(layer, "maxzoom", 24);
        if (min > 24 || max > 24 || min >= max)
        {
            throw new NotSupportedException("Text demand requires an ordered zoom interval in [0,24].");
        }

        string filter = layer.TryGetProperty("filter", out JsonElement value) ? value.GetRawText() : "true";
        using (var filterDocument = JsonDocument.Parse(filter))
        {
            int filterNodes = 0;
            filter = ModernDemandFilter(filterDocument.RootElement, ref filterNodes).ToJsonString();
        }

        _ = MapStyleExpression.Parse(filter);
        string visibility = layout.TryGetProperty("visibility", out value) ? value.GetRawText() : "\"visible\"";
        if (layout.TryGetProperty("visibility", out value))
        {
            if (value.ValueKind == JsonValueKind.Array)
            {
                if (!MapStyleExpression.Parse(visibility).IsFeatureConstant)
                {
                    throw new NotSupportedException("Layer visibility cannot depend on feature data.");
                }
            }
            else if (value.ValueKind != JsonValueKind.String || value.GetString() is not ("none" or "visible"))
            {
                throw new NotSupportedException("Layer visibility must produce visible or none.");
            }
        }

        string visible = $"[\"match\",[\"string\",{visibility}],\"visible\",true,\"none\",false,[\"boolean\",null]]";
        string minimum = min.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string maximum = max.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string expression = $"[\"case\",[\"all\",[\">=\",[\"zoom\"],{minimum}],[\"<\",[\"zoom\"],{maximum}],{visible},{filter}],{field.ToJsonString()},\"\"]";
        return MapStyleExpression.Parse(expression);
    }

    private static JsonNode TextFieldNode(JsonElement layout)
    {
        JsonElement text = layout.GetProperty("text-field");
        JsonNode field = text.ValueKind == JsonValueKind.String ? TextTokens(text.GetString()!) : JsonNode.Parse(text.GetRawText())!;
        if (!layout.TryGetProperty("text-transform", out JsonElement transform) || transform.ValueKind == JsonValueKind.String)
        {
            string literal = String(layout, "text-transform", "none");
            return literal switch
            {
                "none" => field,
                "uppercase" => new JsonArray("upcase", field),
                "lowercase" => new JsonArray("downcase", field),
                _ => throw new NotSupportedException("Unsupported text-transform."),
            };
        }

        if (transform.ValueKind != JsonValueKind.Array)
        {
            throw new NotSupportedException("Text transform must be a supported string expression.");
        }

        return new JsonArray(
            "match",
            new JsonArray("string", JsonNode.Parse(transform.GetRawText())),
            "none",
            field.DeepClone(),
            "uppercase",
            new JsonArray("upcase", field.DeepClone()),
            "lowercase",
            new JsonArray("downcase", field),
            new JsonArray("string", (JsonNode?)null));
    }

    private static bool IsLegacyFilter(JsonElement filter, string op) =>
        (op is "has" or "!has" or "==" or "!=" or ">" or ">=" or "<" or "<=" or "in" or "!in")
        && filter.GetArrayLength() > 1 && filter[1].ValueKind == JsonValueKind.String
        && !filter.EnumerateArray().Any(item => item.ValueKind == JsonValueKind.Array);

    private static JsonNode ModernDemandFilter(JsonElement filter, ref int nodes)
    {
        if (++nodes > 1024)
        {
            throw new NotSupportedException("Filter preparation limit exceeded.");
        }

        if (filter.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            return JsonValue.Create(filter.GetBoolean())!;
        }

        if (filter.ValueKind != JsonValueKind.Array || filter.GetArrayLength() == 0 || filter[0].ValueKind != JsonValueKind.String)
        {
            throw new NotSupportedException("Expected a boolean filter expression.");
        }

        string op = filter[0].GetString()!;
        if (op is "all" or "any" or "none")
        {
            if (filter.GetArrayLength() == 1)
            {
                return JsonValue.Create(op != "any")!;
            }

            var children = new JsonArray(op == "none" ? "any" : op);
            for (int index = 1; index < filter.GetArrayLength(); index++)
            {
                children.Add(ModernDemandFilter(filter[index], ref nodes));
            }

            return op == "none" ? new JsonArray("!", children) : children;
        }

        if (op is "has" or "!has" && IsLegacyFilter(filter, op))
        {
            string key = filter[1].GetString()!;
            if (filter.GetArrayLength() != 2 || (key.StartsWith('$') && key is not ("$id" or "$type")))
            {
                throw new NotSupportedException("Unsupported legacy existence filter key or arity.");
            }

            JsonNode value = key == "$id" ? new JsonArray("id")
                : key == "$type" ? new JsonArray("geometry-type") : new JsonArray("get", key);
            return new JsonArray(op == "has" ? "!=" : "==", value, null);
        }

        if (IsLegacyFilter(filter, op))
        {
            throw new NotSupportedException("Eligible text demand requires modern expression filters.");
        }

        return new JsonArray("boolean", JsonNode.Parse(filter.GetRawText()));
    }

    private static MapStyle ParseCore(string json, string schemaId, string version, string sourceId, IReadOnlyDictionary<string, TextLayout2D>? icons, IReadOnlyDictionary<string, MapLibreTextCatalog>? texts, IReadOnlyDictionary<string, MapPreparedSprite>? rasters, bool preparedLineMetrics = false)
    {
        if (rasters is { Count: > 4096 })
        {
            throw new ArgumentOutOfRangeException(nameof(rasters));
        }

        if (texts is { Count: > 4096 })
        {
            throw new ArgumentOutOfRangeException(nameof(texts));
        }

        if (icons is { Count: > 4096 })
        {
            throw new ArgumentOutOfRangeException(nameof(icons));
        }

        ArgumentNullException.ThrowIfNull(json);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceId);
        if (json.Length > 4 * 1024 * 1024)
        {
            throw new ArgumentException("Style exceeds the 4 MiB character limit.", nameof(json));
        }

        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 32 });
        JsonElement root = document.RootElement;
        Check(root, "version", "name", "metadata", "sources", "layers", "center", "zoom", "bearing", "pitch", "glyphs", "sprite");
        if (root.GetProperty("version").GetInt32() != 8)
        {
            throw new NotSupportedException("Only MapLibre style version 8 is supported.");
        }

        JsonElement source = root.GetProperty("sources").GetProperty(sourceId);
        if (source.GetProperty("type").GetString() != "vector")
        {
            throw new NotSupportedException("The bound source must be vector MVT.");
        }

        JsonElement input = root.GetProperty("layers");
        if (input.GetArrayLength() > 4096)
        {
            throw new NotSupportedException("At most 4096 style layers are supported.");
        }

        var layers = new List<MapStyleLayer>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        SRgba<float> background = default;
        bool hasBackground = false;
        int gradientPasses = 0;
        foreach (JsonElement original in input.EnumerateArray())
        {
            JsonElement layer = original;
            string id = Text(layer, "id");
            if (!ids.Add(id))
            {
                throw new ArgumentException($"Duplicate layer id: {id}.", nameof(json));
            }

            JsonElement layout = Object(layer, "layout");
            MapStyleExpression? visibilityExpression = layout.ValueKind != JsonValueKind.Undefined && layout.TryGetProperty("visibility", out JsonElement visibilityValue) && visibilityValue.ValueKind == JsonValueKind.Array
                ? MapStyleExpression.Parse(visibilityValue.GetRawText()) : null;
            string visibility = visibilityExpression is null ? String(layout, "visibility", "visible") : "visible";
            if (visibility == "none")
            {
                continue;
            }

            if (visibility != "visible")
            {
                throw new NotSupportedException($"Invalid visibility in layer {id}.");
            }

            if (!preparedLineMetrics && original.TryGetProperty("paint", out JsonElement originalPaint) && originalPaint.TryGetProperty("line-gradient", out _))
            {
                throw new NotSupportedException("Line gradients require explicitly prepared GeoJSON lineMetrics sources.");
            }

            Func<MapStyleLayer, MapTileFeature, double, MapStyleLayer?>? resolve = null;
            layer = Text(original, "type") == "background" ? original : MapLibreDynamicPaint.Prepare(original, out resolve);
            layout = Object(layer, "layout");
            Check(layer, "id", "type", "source", "source-layer", "minzoom", "maxzoom", "filter", "layout", "paint", "metadata");
            string type = Text(layer, "type");
            JsonElement paint = Object(layer, "paint");
            double minZoom = Number(layer, "minzoom", 0);
            double maxZoom = Number(layer, "maxzoom", 24);
            if (minZoom < 0 || maxZoom > 24 || minZoom >= maxZoom)
            {
                throw new NotSupportedException($"Invalid zoom range in layer {id}.");
            }

            if (type == "background")
            {
                Check(layout, "visibility");
                Check(paint, "background-color", "background-opacity", "background-pattern");
                if (layer.TryGetProperty("filter", out _))
                {
                    throw new NotSupportedException("Background passes cannot have feature filters.");
                }

                if (paint.ValueKind != JsonValueKind.Undefined && paint.TryGetProperty("background-pattern", out JsonElement pattern))
                {
                    if (rasters is null)
                    {
                        throw new NotSupportedException("Background patterns require a prepared raster catalog.");
                    }

                    MapStyleExpression selector = MapLibreDynamicPaint.ParsePatternPolicy("background-pattern", pattern);
                    MapStyleExpression alpha = paint.TryGetProperty("background-opacity", out JsonElement patternOpacity)
                        ? MapLibreDynamicPaint.ParseNumericPolicy("background-opacity", patternOpacity) : MapStyleExpression.Parse("1");
                    var patternRule = new MapStyleRule(minZoom: Math.Min(minZoom, 22.999), maxZoom: Math.Min(maxZoom, 23), visibilityExpression: visibilityExpression);
                    layers.Add(MapStyleLayer.BackgroundPatternPass(rasters, selector, patternRule, alpha));
                    hasBackground = true;
                    continue;
                }

                MapStyleExpression? backgroundColorExpression = paint.ValueKind != JsonValueKind.Undefined && paint.TryGetProperty("background-color", out JsonElement bgColor) && bgColor.ValueKind == JsonValueKind.Array
                    ? MapStyleExpression.Parse(bgColor.GetRawText()) : null;
                MapStyleExpression? backgroundOpacityExpression = paint.ValueKind != JsonValueKind.Undefined && paint.TryGetProperty("background-opacity", out JsonElement bgOpacity) && bgOpacity.ValueKind == JsonValueKind.Array
                    ? MapStyleExpression.Parse(bgOpacity.GetRawText()) : null;
                SRgba<float> literal = backgroundColorExpression is null ? Color(paint, "background-color", backgroundOpacityExpression is null ? Number(paint, "background-opacity", 1) : 1) : new(0, 0, 0, 1);
                if (backgroundColorExpression is not null && backgroundOpacityExpression is null)
                {
                    backgroundOpacityExpression = MapStyleExpression.Parse(Number(paint, "background-opacity", 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
                }

                if (!hasBackground && layers.Count == 0 && minZoom == 0 && maxZoom == 24 && backgroundColorExpression is null && backgroundOpacityExpression is null && visibilityExpression is null)
                {
                    background = literal;
                }
                else
                {
                    var backgroundRule = new MapStyleRule(minZoom: Math.Min(minZoom, 22.999), maxZoom: Math.Min(maxZoom, 23), visibilityExpression: visibilityExpression);
                    layers.Add(MapStyleLayer.BackgroundPass(literal, backgroundRule, backgroundColorExpression, backgroundOpacityExpression));
                }

                hasBackground = true;
                continue;
            }

            if (Text(layer, "source") != sourceId)
            {
                throw new NotSupportedException($"Layer {id} uses a different source; multi-source sessions are unsupported.");
            }

            string sourceLayer = Text(layer, "source-layer");
            MapGeometryType? geometry = type switch
            {
                "fill" => MapGeometryType.Polygon,
                "line" => null,
                "circle" => MapGeometryType.Point,
                "symbol" => String(layout, "symbol-placement", "point") is "line" or "line-center" ? MapGeometryType.LineString : MapGeometryType.Point,
                _ => throw new NotSupportedException($"Unsupported layer type {type} in {id}."),
            };

            // The engine camera ends at 22; a spec maxzoom of 24 includes that endpoint.
            var rule = new MapStyleRule(minZoom: Math.Min(minZoom, 22.999), maxZoom: Math.Min(maxZoom, 23), geometryType: geometry, sortKeyExpression: type is "fill" or "line" or "circle" or "symbol" && layout.ValueKind != JsonValueKind.Undefined && layout.TryGetProperty(type + "-sort-key", out JsonElement sortKey) ? MapStyleExpression.Parse(sortKey.GetRawText()) : null, visibilityExpression: visibilityExpression, avoidSymbolEdges: type == "symbol" && SymbolAvoidEdges(layout))
            {
                IncludePolygonOutlines = type == "line",
                FeaturePredicate = layer.TryGetProperty("filter", out JsonElement filter) ? CompileFilter(filter) : null,
                FilterUsesZoom = UsesZoom(filter),
            };

            if (type == "symbol" && layout.ValueKind != JsonValueKind.Undefined && layout.TryGetProperty("symbol-avoid-edges", out JsonElement edges) && edges.ValueKind == JsonValueKind.Array)
            {
                rule = rule.WithAvoidSymbolEdges(MapStyleExpression.Parse(edges.GetRawText()));
            }

            (Vector2 translation, MapStyleExpression? translationExpression) = Translation(paint, type);
            if (type == "fill" && paint.ValueKind != JsonValueKind.Undefined && paint.TryGetProperty("fill-pattern", out JsonElement fillPattern))
            {
                Check(layout, "visibility", "fill-sort-key");
                Check(paint, "fill-layer-blend", "fill-layer-opacity", "fill-color", "fill-opacity", "fill-antialias", "fill-rounded-corner-distance", "fill-pattern", "fill-translate", "fill-translate-anchor");
                if (rasters is null)
                {
                    throw new NotSupportedException("Fill patterns require a prepared raster catalog.");
                }

                MapStyleExpression selector = MapLibreDynamicPaint.ParsePatternPolicy("fill-pattern", fillPattern);
                MapStyleExpression? opacity = paint.TryGetProperty("fill-opacity", out JsonElement fillOpacity) ? MapLibreDynamicPaint.ParseNumericPolicy("fill-opacity", fillOpacity) : null;
                layers.Add(LayerOpacityStyle(FillAntialiasStyle(MapStyleLayer.FillPatternPass(sourceLayer, rasters, selector, rule, opacity, translation, translationExpression), paint), original, type));
                continue;
            }

            int firstPass = layers.Count;
            SRgba<float> color = Color(paint, type + "-color", Number(paint, type + "-opacity", 1));
            switch (type)
            {
                case "symbol":
                    bool hasText = layout.ValueKind != JsonValueKind.Undefined && layout.TryGetProperty("text-field", out _);
                    bool hasIcon = layout.ValueKind != JsonValueKind.Undefined && layout.TryGetProperty("icon-image", out _);
                    MapStyleLayer symbol = hasText && hasIcon ? PairedSymbol(id, sourceLayer, layout, paint, rule, icons, texts, rasters)
                        : hasText ? TextSymbol(id, sourceLayer, layout, paint, rule, texts)
                        : Symbol(sourceLayer, layout, paint, rule, icons, rasters);
                    if (hasIcon && !hasText)
                    {
                        symbol = IconLineStyle(symbol, layout);
                    }

                    if (layout.ValueKind != JsonValueKind.Undefined && layout.TryGetProperty("symbol-z-order", out JsonElement zOrder) && zOrder.ValueKind == JsonValueKind.Array)
                    {
                        symbol = symbol.WithSymbolZOrder(MapStyleExpression.Parse(zOrder.GetRawText()));
                    }
                    else
                    {
                        symbol = symbol.WithSymbolZOrder(String(layout, "symbol-z-order", "auto") switch
                        {
                            "auto" => MapSymbolZOrder.Auto,
                            "viewport-y" => MapSymbolZOrder.ViewportY,
                            "source" => MapSymbolZOrder.Source,
                            _ => throw new NotSupportedException("Unsupported symbol-z-order."),
                        });
                    }

                    layers.Add(symbol);
                    break;
                case "fill":
                    Check(layout, "visibility", "fill-sort-key");
                    Check(paint, "fill-layer-blend", "fill-layer-opacity", "fill-color", "fill-opacity", "fill-antialias", "fill-rounded-corner-distance", "fill-outline-color", "fill-translate", "fill-translate-anchor");
                    layers.Add(FillAntialiasStyle(new(sourceLayer, color, rule: rule, outlineColor: paint.ValueKind != JsonValueKind.Undefined && paint.TryGetProperty("fill-outline-color", out _) ? Color(paint, "fill-outline-color", Number(paint, "fill-opacity", 1)) : null, translation: translation, translationExpression: translationExpression), paint));
                    break;
                case "circle":
                    Check(layout, "visibility", "circle-sort-key");
                    Check(paint, "circle-color", "circle-opacity", "circle-blur", "circle-radius", "circle-stroke-width", "circle-stroke-color", "circle-stroke-opacity", "circle-translate", "circle-translate-anchor", "circle-pitch-alignment", "circle-pitch-scale");
                    float radius = (float)Number(paint, "circle-radius", 5);
                    float circleWidth = (float)Number(paint, "circle-stroke-width", 0);
                    if (!float.IsFinite(radius) || radius < 0 || !float.IsFinite(circleWidth) || circleWidth < 0)
                    {
                        throw new NotSupportedException("Circle radius and stroke width must be finite and nonnegative.");
                    }

                    if (radius > 0 || circleWidth > 0)
                    {
                        var circle = new MapStyleLayer(sourceLayer, color, pointRadius: radius, rule: rule, circleStrokeWidth: circleWidth, circleStrokeColor: Color(paint, "circle-stroke-color", Number(paint, "circle-stroke-opacity", 1)), translation: translation, translationExpression: translationExpression);
                        if (paint.ValueKind != JsonValueKind.Undefined && paint.TryGetProperty("circle-blur", out JsonElement circleBlur))
                        {
                            circle = circle.WithCircleBlur(MapStyleExpression.Parse(circleBlur.GetRawText()));
                        }

                        layers.Add(circle);
                    }

                    break;
                case "line":
                    Check(layout, "visibility", "line-cap", "line-join", "line-miter-limit", "line-round-limit", "line-sort-key");
                    Check(paint, "line-pattern", "line-layer-blend", "line-layer-opacity", "line-color", "line-opacity", "line-blur", "line-gradient", "line-width", "line-dasharray", "line-translate", "line-translate-anchor", "line-offset", "line-gap-width");
                    float width = (float)Number(paint, "line-width", 1);
                    if (width <= 0)
                    {
                        break;
                    }

                    var stroke = new StrokeStyle2D
                    {
                        Width = width,
                        EdgeSoftness = (float)Number(paint, "line-blur", 0),
                        Cap = String(layout, "line-cap", "butt") switch
                        {
                            "butt" => LineCap2D.Butt,
                            "round" => LineCap2D.Round,
                            "square" => LineCap2D.Square,
                            _ => throw new NotSupportedException("Unsupported line-cap."),
                        },
                        Join = String(layout, "line-join", "miter") switch
                        {
                            "miter" => LineJoin2D.Miter,
                            "round" => LineJoin2D.Round,
                            "bevel" => LineJoin2D.Bevel,
                            _ => throw new NotSupportedException("Unsupported line-join."),
                        },
                        MiterLimit = (float)Number(layout, "line-miter-limit", 2),
                        RoundLimit = (float)Number(layout, "line-round-limit", 1.05),
                    };
                    MapDashStyle? dash = null;
                    if (paint.ValueKind != JsonValueKind.Undefined && paint.TryGetProperty("line-dasharray", out JsonElement pattern))
                    {
                        // Spec units are multiples of line width; engine units are logical pixels.
                        dash = new MapDashStyle(pattern.EnumerateArray().Select(value => value.GetSingle() * width).ToArray());
                    }

                    MapStyleExpression? offsetExpression = paint.ValueKind != JsonValueKind.Undefined && paint.TryGetProperty("line-offset", out JsonElement offsetValue) && offsetValue.ValueKind == JsonValueKind.Array ? MapStyleExpression.Parse(offsetValue.GetRawText()) : null;
                    MapStyleExpression? gapExpression = paint.ValueKind != JsonValueKind.Undefined && paint.TryGetProperty("line-gap-width", out JsonElement gapValue) && gapValue.ValueKind == JsonValueKind.Array ? MapStyleExpression.Parse(gapValue.GetRawText()) : null;
                    layers.Add(new(sourceLayer, color, stroke, rule: rule, dash: dash, translation: translation, translationExpression: translationExpression, lineOffset: offsetExpression is null ? (float)Number(paint, "line-offset", 0) : 0, lineOffsetExpression: offsetExpression, lineGapWidth: gapExpression is null ? (float)Number(paint, "line-gap-width", 0) : 0, lineGapWidthExpression: gapExpression));
                    if (paint.ValueKind != JsonValueKind.Undefined && paint.TryGetProperty("line-gradient", out JsonElement gradient))
                    {
                        if (++gradientPasses > 16)
                        {
                            throw new NotSupportedException("Prepared gradient style capacity exceeded.");
                        }

                        var colors = new MapLineGradient(MapStyleExpression.ParseLineGradient(gradient.GetRawText()));
                        JsonElement gradientPaint = Object(original, "paint");
                        MapStyleExpression? alpha = gradientPaint.TryGetProperty("line-opacity", out JsonElement alphaValue)
                            ? MapLibreDynamicPaint.ParseNumericPolicy("line-opacity", alphaValue) : null;
                        layers[^1] = layers[^1].WithLineGradient(colors, alpha);
                    }

                    break;
            }

            if (type == "symbol")
            {
                if (layers[firstPass].CompanionLabel is null && (OptionalExpression(layout, "icon-optional") is not null || OptionalExpression(layout, "text-optional") is not null))
                {
                    throw new NotSupportedException("Camera optional-member flags require paired icon/text placement.");
                }

                for (int pass = firstPass; pass < layers.Count; pass++)
                {
                    MapStyleLayer symbols = layers[pass];
                    bool textOnly = symbols.CompanionLabel is null && layout.TryGetProperty("text-field", out _);
                    layers[pass] = symbols.WithLabelPolicies(OverlapPolicy(symbols.Label, layout, textOnly ? "text" : "icon"), OverlapPolicy(symbols.CompanionLabel, layout, "text"));
                }
            }

            foreach ((string property, MapFlatPitchProperty policy, JsonElement group) in new[]
            {
                ("circle-pitch-alignment", MapFlatPitchProperty.CircleAlignment, paint),
                ("circle-pitch-scale", MapFlatPitchProperty.CircleScale, paint),
                ("icon-pitch-alignment", MapFlatPitchProperty.IconAlignment, layout),
                ("text-pitch-alignment", MapFlatPitchProperty.TextAlignment, layout),
            })
            {
                if (group.ValueKind == JsonValueKind.Undefined || !group.TryGetProperty(property, out JsonElement value))
                {
                    continue;
                }

                var expression = MapStyleExpression.Parse(value.GetRawText());
                if (!expression.IsFeatureConstant || (value.ValueKind != JsonValueKind.Array &&
                    (value.ValueKind != JsonValueKind.String || (value.GetString() is not ("map" or "viewport") && !(type == "symbol" && value.GetString() == "auto")))))
                {
                    throw new NotSupportedException("Pitch policy must be a supported literal or camera expression.");
                }

                for (int pass = firstPass; pass < layers.Count; pass++)
                {
                    layers[pass] = layers[pass].WithFlatPitchPolicy(policy, expression);
                }
            }

            if (type == "line" && Object(original, "paint") is { ValueKind: JsonValueKind.Object } originalLine && originalLine.TryGetProperty("line-pattern", out JsonElement linePattern))
            {
                if (rasters is null || originalLine.TryGetProperty("line-dasharray", out _) || originalLine.TryGetProperty("line-gradient", out _))
                {
                    throw new NotSupportedException("Line patterns require prepared color images and cannot combine dash/gradient.");
                }

                MapStyleExpression selector = MapLibreDynamicPaint.ParsePatternPolicy("line-pattern", linePattern);
                MapStyleExpression? alpha = originalLine.TryGetProperty("line-opacity", out JsonElement opacityValue) ? MapLibreDynamicPaint.ParseNumericPolicy("line-opacity", opacityValue) : null;
                MapStyleExpression floorWidth = originalLine.TryGetProperty("line-width", out JsonElement widthValue) ? MapLibreDynamicPaint.ParseNumericPolicy("line-width", widthValue) : MapStyleExpression.Parse("1");
                for (int pass = firstPass; pass < layers.Count; pass++)
                {
                    layers[pass] = layers[pass].WithLinePattern(rasters, selector, alpha, floorWidth);
                }
            }

            for (int pass = firstPass; pass < layers.Count; pass++)
            {
                layers[pass] = LayerOpacityStyle(layers[pass], original, type);
            }

            for (int pass = firstPass; pass < layers.Count && resolve is not null; pass++)
            {
                MapStyleLayer basis = layers[pass];
                basis.ResolvePaint = (feature, zoom) => resolve(basis, feature, zoom);
            }
        }

        return new(schemaId, version, background, layers);
    }

    private static MapStyleLayer LayerOpacityStyle(MapStyleLayer layer, JsonElement original, string type)
    {
        JsonElement paint = Object(original, "paint");
        if (type is "fill" or "line" && paint.ValueKind != JsonValueKind.Undefined)
        {
            if (paint.TryGetProperty(type + "-layer-opacity", out JsonElement value))
            {
                layer = layer.WithLayerOpacity(MapStyleExpression.Parse(value.GetRawText()));
            }

            if (paint.TryGetProperty(type + "-layer-blend", out JsonElement blend))
            {
                layer = layer.WithLayerBlend(blend.ValueKind == JsonValueKind.String ? blend.GetString()! : throw new NotSupportedException("Layer blend requires a literal enum."));
            }
        }

        return layer;
    }

    private static float InitialCollisionPadding(JsonElement layout, string prefix)
        => layout.TryGetProperty(prefix + "-padding", out JsonElement value) && value.ValueKind == JsonValueKind.Number ? (float)Number(layout, prefix + "-padding", 2) : 2;

    private static MapLabelStyle CollisionPaddingStyle(MapLabelStyle style, JsonElement layout, string prefix)
    {
        if (!layout.TryGetProperty(prefix + "-padding", out JsonElement value))
        {
            return style;
        }

        bool text = prefix == "text";
        bool expression = value.ValueKind == JsonValueKind.Array && value.GetArrayLength() > 0 && value[0].ValueKind == JsonValueKind.String;
        string json = expression || value.ValueKind != JsonValueKind.Array ? value.GetRawText() : "[\"literal\"," + value.GetRawText() + "]";
        var parsed = MapStyleExpression.Parse(json);
        if (text && !parsed.IsFeatureConstant)
        {
            throw new NotSupportedException("Text padding expressions must be camera-only.");
        }

        if (text)
        {
            parsed = MapStyleExpression.Parse("[\"number\"," + json + "]");
        }

        MapLabelStyle result = style.WithCollisionPadding(parsed);
        if (!expression)
        {
            _ = result.ResolveCollisionPadding(0);
        }

        return result;
    }

    private static MapLabelStyle? OverlapPolicy(MapLabelStyle? style, JsonElement layout, string prefix)
    {
        if (style is null || layout.ValueKind == JsonValueKind.Undefined)
        {
            return style;
        }

        style = CollisionPaddingStyle(style, layout, prefix);
        if (layout.TryGetProperty(prefix + "-allow-overlap", out JsonElement allow) && allow.ValueKind == JsonValueKind.Array)
        {
            style = style.WithAllowOverlap(MapStyleExpression.Parse(allow.GetRawText()));
        }

        if (layout.TryGetProperty(prefix + "-ignore-placement", out JsonElement ignore) && ignore.ValueKind == JsonValueKind.Array)
        {
            style = style.WithIgnorePlacement(MapStyleExpression.Parse(ignore.GetRawText()));
        }

        if (!layout.TryGetProperty(prefix + "-overlap", out JsonElement value))
        {
            return style;
        }

        if (value.ValueKind == JsonValueKind.String)
        {
            return style.WithOverlap(value.GetString() switch
            {
                "never" => MapSymbolOverlap.Never,
                "always" => MapSymbolOverlap.Always,
                "cooperative" => MapSymbolOverlap.Cooperative,
                _ => throw new NotSupportedException("Unsupported symbol overlap mode."),
            });
        }

        if (value.ValueKind != JsonValueKind.Array)
        {
            throw new NotSupportedException("Symbol overlap requires a string or camera expression.");
        }

        return style.WithOverlap(MapStyleExpression.Parse(value.GetRawText()));
    }

    private static JsonNode TextTokens(string text)
    {
        if (text.Length > 65536)
        {
            throw new NotSupportedException("Text field character limit exceeded.");
        }

        var result = new JsonArray("concat");
        int cursor = 0;
        foreach (Match match in Regex.Matches(text, @"\{([^{}]+)\}", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking))
        {
            if (result.Count > 1024)
            {
                throw new NotSupportedException("Text token count limit exceeded.");
            }

            if (match.Index > cursor)
            {
                result.Add((JsonNode?)JsonValue.Create(text[cursor..match.Index]));
            }

            result.Add((JsonNode)new JsonArray("to-string", new JsonArray("get", match.Groups[1].Value)));
            cursor = match.Index + match.Length;
        }

        if (cursor == 0)
        {
            return JsonValue.Create(text)!;
        }

        if (cursor < text.Length)
        {
            result.Add((JsonNode?)JsonValue.Create(text[cursor..]));
        }

        return result;
    }

    private static MapStyleLayer PairedSymbol(string id, string sourceLayer, JsonElement layout, JsonElement paint, MapStyleRule rule, IReadOnlyDictionary<string, TextLayout2D>? icons, IReadOnlyDictionary<string, MapLibreTextCatalog>? texts, IReadOnlyDictionary<string, MapPreparedSprite>? rasters)
    {
        JsonElement Component(JsonElement value, string excludedPrefix)
        {
            if (value.ValueKind == JsonValueKind.Undefined)
            {
                return value;
            }

            var node = new JsonObject();
            foreach (JsonProperty property in value.EnumerateObject())
            {
                if (!property.Name.StartsWith(excludedPrefix, StringComparison.Ordinal) && property.Name is not ("icon-text-fit" or "icon-text-fit-padding"))
                {
                    node.Add(property.Name, JsonNode.Parse(property.Value.GetRawText()));
                }
            }

            using var document = JsonDocument.Parse(node.ToJsonString());
            return document.RootElement.Clone();
        }

        (MapIconTextFit mode, Vector4 padding, MapStyleExpression? modeExpression, MapStyleExpression? paddingExpression) = IconFit(layout);
        if (String(layout, "symbol-placement", "point") != "point" &&
            (mode != MapIconTextFit.None || padding != Vector4.Zero || modeExpression is not null || paddingExpression is not null))
        {
            throw new NotSupportedException("Line pair icon fitting is not implemented.");
        }

        MapStyleLayer icon = Symbol(sourceLayer, Component(layout, "text-"), Component(paint, "text-"), rule, icons, rasters, mode != MapIconTextFit.None || modeExpression is not null || paddingExpression is not null);
        icon = IconLineStyle(icon, Component(layout, "text-"));
        MapStyleLayer text = TextSymbol(id, sourceLayer, Component(layout, "icon-"), Component(paint, "icon-"), rule, texts);
        MapStyleLayer paired = MapStyleLayer.PairedSymbols(sourceLayer, icon.Label!, text.Label!, rule, OptionalFlag(layout, "icon-optional"), OptionalFlag(layout, "text-optional")).WithIconTextFit(mode, padding);
        paired = paired.WithOptionalMembers(OptionalExpression(layout, "icon-optional"), OptionalExpression(layout, "text-optional"));
        return modeExpression is null && paddingExpression is null ? paired : paired.WithIconTextFitExpressions(modeExpression, paddingExpression);
    }

    private static (MapIconTextFit Mode, Vector4 Padding, MapStyleExpression? ModeExpression, MapStyleExpression? PaddingExpression) IconFit(JsonElement layout)
    {
        MapIconTextFit mode = MapIconTextFit.None;
        MapStyleExpression? modeExpression = null;
        MapStyleExpression? paddingExpression = null;
        if (layout.ValueKind != JsonValueKind.Undefined && layout.TryGetProperty("icon-text-fit", out JsonElement fit))
        {
            if (fit.ValueKind == JsonValueKind.Array)
            {
                modeExpression = MapStyleExpression.Parse(fit.GetRawText());
            }
            else
            {
                mode = fit.ValueKind == JsonValueKind.String ? fit.GetString() switch
                {
                    "none" => MapIconTextFit.None,
                    "width" => MapIconTextFit.Width,
                    "height" => MapIconTextFit.Height,
                    "both" => MapIconTextFit.Both,
                    _ => throw new NotSupportedException("Invalid icon-text-fit mode."),
                } : throw new NotSupportedException("Invalid icon-text-fit mode.");
            }
        }

        Vector4 padding = default;
        if (layout.ValueKind != JsonValueKind.Undefined && layout.TryGetProperty("icon-text-fit-padding", out JsonElement values))
        {
            if (values.ValueKind == JsonValueKind.Array && values.GetArrayLength() > 0 && values[0].ValueKind == JsonValueKind.String)
            {
                paddingExpression = MapStyleExpression.Parse(values.GetRawText());
            }
            else
            {
                if (values.ValueKind != JsonValueKind.Array || values.GetArrayLength() != 4)
                {
                    throw new NotSupportedException("Icon text fit padding requires four literal values.");
                }

                float[] numbers = new float[4];
                for (int index = 0; index < 4; index++)
                {
                    if (values[index].ValueKind != JsonValueKind.Number || !values[index].TryGetDouble(out double value) || !double.IsFinite(value) || value < 0 || value > 512)
                    {
                        throw new NotSupportedException("Icon fit padding must be finite numeric values in[0,512].");
                    }

                    numbers[index] = (float)value;
                }

                padding = new(numbers[0], numbers[1], numbers[2], numbers[3]);
            }
        }

        if (modeExpression is { IsFeatureConstant: false } || paddingExpression is { IsFeatureConstant: false })
        {
            throw new NotSupportedException("Icon fitting expressions must be camera-only.");
        }

        return (mode, padding, modeExpression, paddingExpression);
    }

    private static MapLibreTextLayoutOptions TextLayoutOptions(JsonElement layout)
    {
        foreach (string property in new[] { "text-max-width", "text-line-height", "text-letter-spacing" })
        {
            if (layout.TryGetProperty(property, out JsonElement value) && value.ValueKind != JsonValueKind.Number)
            {
                throw new NotSupportedException("Text preparation requires static numeric typography.");
            }
        }

        return new(
            (float)Number(layout, "text-max-width", 10),
            (float)Number(layout, "text-line-height", 1.2),
            (float)Number(layout, "text-letter-spacing", 0, allowNegative: true),
            PreparedTextJustify(layout));
    }

    private static string PreparedTextJustify(JsonElement layout)
    {
        if (layout.TryGetProperty("text-justify", out JsonElement justification) && justification.ValueKind != JsonValueKind.String)
        {
            throw new NotSupportedException("Text preparation requires static justification.");
        }

        string justify = String(layout, "text-justify", "center");
        if (justify is not ("auto" or "left" or "center" or "right"))
        {
            throw new NotSupportedException("Unsupported text justification.");
        }

        string placement = String(layout, "symbol-placement", "point");
        bool dynamicAlignment = layout.TryGetProperty("text-rotation-alignment", out JsonElement rotationAlignment) && rotationAlignment.ValueKind != JsonValueKind.String;
        if (placement is "line" or "line-center" && !dynamicAlignment && String(layout, "text-rotation-alignment", "auto") != "viewport")
        {
            // Tangent-oriented line text is centered regardless of the paragraph preference.
            return "center";
        }

        if (justify != "auto")
        {
            return justify;
        }

        if (placement is not ("point" or "line" or "line-center") ||
            layout.TryGetProperty("text-variable-anchor", out _) || layout.TryGetProperty("text-variable-anchor-offset", out _))
        {
            throw new NotSupportedException("Auto justification requires a fixed point anchor and matching prepared paragraph alignment.");
        }

        return String(layout, "text-anchor", "center") switch
        {
            "left" or "top-left" or "bottom-left" => "left",
            "right" or "top-right" or "bottom-right" => "right",
            "center" or "top" or "bottom" => "center",
            _ => throw new NotSupportedException("Unsupported fixed text anchor."),
        };
    }

    private static MapStyleLayer TextSymbol(string id, string sourceLayer, JsonElement layout, JsonElement paint, MapStyleRule rule, IReadOnlyDictionary<string, MapLibreTextCatalog>? texts)
    {
        Check(layout, "visibility", "symbol-sort-key", "symbol-z-order", "symbol-avoid-edges", "symbol-placement", "text-field", "text-font", "text-size", "text-max-width", "text-line-height", "text-letter-spacing", "text-justify", "text-anchor", "text-offset", "text-radial-offset", "text-variable-anchor", "text-variable-anchor-offset", "text-padding", "text-allow-overlap", "text-overlap", "text-optional", "text-ignore-placement", "text-transform", "symbol-spacing", "text-keep-upright", "text-max-angle", "text-rotate", "text-rotation-alignment", "text-pitch-alignment");
        _ = OptionalFlag(layout, "text-optional");
        Check(paint, "text-color", "text-opacity", "text-halo-width", "text-halo-color", "text-halo-blur", "text-translate", "text-translate-anchor");
        if (texts is null || !texts.TryGetValue(id, out MapLibreTextCatalog? catalog) || catalog is null)
        {
            throw new NotSupportedException("Text requires a prepared catalog keyed by style layer id.");
        }

        bool glyphFields = catalog.GlyphRuns is not null;
        if (!glyphFields && paint.ValueKind != JsonValueKind.Undefined && paint.TryGetProperty("text-halo-blur", out _))
        {
            throw new NotSupportedException("Text halo blur requires explicitly prepared glyph fields.");
        }

        MapLibreTextLayoutOptions expectedLayout = catalog.LayoutOptions;
        MapLibreTextLayoutOptions requestedLayout = TextLayoutOptions(layout);
        if (requestedLayout.MaxWidth != expectedLayout.MaxWidth
            || requestedLayout.LineHeight != expectedLayout.LineHeight
            || requestedLayout.LetterSpacing != expectedLayout.LetterSpacing
            || requestedLayout.Justify != expectedLayout.Justify)
        {
            throw new NotSupportedException("Text wrapping, spacing and justification must match the prepared catalog.");
        }

        string placementName = String(layout, "symbol-placement", "point");
        MapLabelPlacement placement = placementName switch
        {
            "point" => MapLabelPlacement.Point,
            "line" or "line-center" => MapLabelPlacement.AlongLine,
            _ => throw new NotSupportedException("Unsupported text symbol-placement."),
        };
        MapStyleExpression? spacingExpression = LinePolicyExpression(layout, "symbol-spacing", placementName == "line");
        MapStyleExpression? uprightExpression = LinePolicyExpression(layout, "text-keep-upright", placement != MapLabelPlacement.Point);
        MapStyleExpression? angleExpression = LinePolicyExpression(layout, "text-max-angle", placement != MapLabelPlacement.Point);
        float spacing = spacingExpression is null ? (float)Number(layout, "symbol-spacing", 250) : 250;
        if (!float.IsFinite(spacing) || spacing < 1)
        {
            throw new NotSupportedException("symbol-spacing must be finite and at least one logical pixel.");
        }

        bool upright = uprightExpression is not null || !layout.TryGetProperty("text-keep-upright", out JsonElement uprightValue) || uprightValue.GetBoolean();
        float maxAngle = angleExpression is null ? (float)Number(layout, "text-max-angle", 45) : 45;
        string[] fonts = layout.TryGetProperty("text-font", out JsonElement fontValue)
            ? fontValue.EnumerateArray().Select(value => value.GetString() ?? throw new NotSupportedException("Invalid text-font.")).ToArray()
            : ["Open Sans Regular", "Arial Unicode MS Regular"];
        MapStyleExpression? sizeExpression = null;
        if (layout.TryGetProperty("text-size", out JsonElement textSizeValue) && textSizeValue.ValueKind == JsonValueKind.Array)
        {
            var scaleNode = new JsonArray("/", JsonNode.Parse(textSizeValue.GetRawText()), JsonValue.Create(catalog.Size));
            sizeExpression = MapStyleExpression.Parse(scaleNode.ToJsonString());
        }

        float textSize = sizeExpression is null ? (float)Number(layout, "text-size", 16) : catalog.Size;
        if (!fonts.SequenceEqual(catalog.Fonts, StringComparer.Ordinal) || !float.IsFinite(textSize) || textSize < 0)
        {
            throw new NotSupportedException("text-font must match the shaped catalog and text-size must be finite and nonnegative.");
        }

        float pointScale = textSize / catalog.Size;
        if (!float.IsFinite(pointScale))
        {
            throw new NotSupportedException("Prepared text scale must be finite.");
        }

        var selector = MapStyleExpression.Parse(TextFieldNode(layout).ToJsonString());
        MapStyleExpression? opacityExpression = paint.ValueKind != JsonValueKind.Undefined && paint.TryGetProperty("text-opacity", out JsonElement opacityValue) && opacityValue.ValueKind == JsonValueKind.Array
            ? MapStyleExpression.Parse(opacityValue.GetRawText()) : null;
        double opacity = opacityExpression is null ? Number(paint, "text-opacity", 1) : 1;
        MapStyleExpression? haloWidthExpression = paint.ValueKind != JsonValueKind.Undefined && paint.TryGetProperty("text-halo-width", out JsonElement haloWidthValue) && haloWidthValue.ValueKind == JsonValueKind.Array
            ? MapStyleExpression.Parse(new JsonArray("*", JsonNode.Parse(haloWidthValue.GetRawText()), 2).ToJsonString()) : null;
        float haloWidth = haloWidthExpression is null ? (float)(2 * Number(paint, "text-halo-width", 0) / (pointScale > 0 ? pointScale : 1)) : 0;
        MapStyleExpression? haloColorExpression = paint.ValueKind != JsonValueKind.Undefined && paint.TryGetProperty("text-halo-color", out JsonElement haloValue) && haloValue.ValueKind == JsonValueKind.Array
            ? MapStyleExpression.Parse(haloValue.GetRawText()) : null;
        SRgba<float> haloColor = haloColorExpression is null && paint.ValueKind != JsonValueKind.Undefined && paint.TryGetProperty("text-halo-color", out _)
            ? Color(paint, "text-halo-color", opacity) : new(0, 0, 0, 0);
        MapStyleExpression? colorExpression = paint.ValueKind != JsonValueKind.Undefined && paint.TryGetProperty("text-color", out JsonElement textColor) && textColor.ValueKind == JsonValueKind.Array
            ? MapStyleExpression.Parse(textColor.GetRawText()) : null;
        SRgba<float> color = colorExpression is null ? Color(paint, "text-color", opacity) : new(0, 0, 0, 1);
        if (opacityExpression is not null || glyphFields)
        {
            colorExpression ??= MapStyleExpression.Parse(paint.TryGetProperty("text-color", out JsonElement literalTextColor) ? literalTextColor.GetRawText() : "\"#000000\"");
            haloColorExpression ??= MapStyleExpression.Parse(paint.TryGetProperty("text-halo-color", out JsonElement literalHaloColor) ? literalHaloColor.GetRawText() : "\"#00000000\"");
        }

        var textPaint = PaintGraph2D.Solid(color);
        var prepared = new Dictionary<string, TextLayout2D>(StringComparer.Ordinal);
        foreach ((string text, TextLayout2D snapshot) in catalog.Layouts)
        {
            if (snapshot.Drawings.Any(drawing => drawing is not TextGeometry2D))
            {
                throw new NotSupportedException("Prepared text requires vector outline snapshots.");
            }

            prepared.Add(text, glyphFields ? snapshot : TextLayout2D.FromDrawings(text, snapshot.Bounds, snapshot.AdvanceBounds, snapshot.LineCount, snapshot.Geometry.Select(geometry => new TextGeometry2D(geometry.Path, textPaint))));
        }

        Vector2 offset = default;
        MapStyleExpression? offsetExpression = null;
        bool radialOffset = layout.TryGetProperty("text-radial-offset", out JsonElement radialValue);
        if (radialOffset)
        {
            offsetExpression = MapStyleExpression.Parse(radialValue.GetRawText());
        }

        if (!radialOffset && layout.TryGetProperty("text-offset", out JsonElement pair))
        {
            if (pair.ValueKind == JsonValueKind.Array && pair.GetArrayLength() > 0 && pair[0].ValueKind == JsonValueKind.String)
            {
                offsetExpression = MapStyleExpression.Parse(pair.GetRawText());
            }
            else
            {
                if (pair.ValueKind != JsonValueKind.Array || pair.GetArrayLength() != 2 || pair[0].ValueKind != JsonValueKind.Number || pair[1].ValueKind != JsonValueKind.Number)
                {
                    throw new NotSupportedException("text-offset requires two em values.");
                }

                offset = new(pair[0].GetSingle() * catalog.Size, pair[1].GetSingle() * catalog.Size);
            }
        }

        Vector2 anchor = String(layout, "text-anchor", "center") switch
        {
            "center" => new(0.5f, 0.5f),
            "left" => new(0, 0.5f),
            "right" => new(1, 0.5f),
            "top" => new(0.5f, 0),
            "bottom" => new(0.5f, 1),
            "top-left" => new(0, 0),
            "top-right" => new(1, 0),
            "bottom-left" => new(0, 1),
            "bottom-right" => new(1, 1),
            _ => throw new NotSupportedException("Unsupported text-anchor."),
        };
        if (placement == MapLabelPlacement.AlongLine && anchor != new Vector2(0.5f, 0.5f))
        {
            throw new NotSupportedException("Prepared line text currently requires a center anchor.");
        }

        (float rotation, MapStyleExpression? rotationExpression) = Rotation(layout, "text-rotate");
        if (!float.IsFinite(rotation))
        {
            throw new NotSupportedException("text-rotate requires finite rotation.");
        }

        (Vector2 screenTranslation, MapStyleExpression? screenExpression) = Translation(paint, "text");
        bool overlap = PlacementBoolean(layout, "text-allow-overlap");
        MapLabelStyle labels = LinePoliciesStyle(VariableAnchorsStyle(TextOffsetStyle(MapLabelStyle.Icons(prepared, selector, placement == MapLabelPlacement.AlongLine ? Vector2.Zero : offset, anchor, !overlap, InitialCollisionPadding(layout, "text"), haloWidth, haloColor, placement, placementName == "line" ? spacing : 0, upright, maxAngle, pointScale: pointScale, pointRotation: rotation, ignorePlacement: IgnorePlacement(layout, "text"), screenTranslation: screenTranslation, screenTranslationExpression: screenExpression, pointRotationExpression: rotationExpression, pointScaleExpression: sizeExpression, colorExpression: colorExpression, colorOpacity: (float)opacity, haloColorExpression: haloColorExpression, opacityExpression: opacityExpression, haloWidthExpression: haloWidthExpression), offsetExpression, catalog.Size, radialOffset, offset), layout, catalog.Size), spacingExpression, uprightExpression, angleExpression);
        if (layout.TryGetProperty("text-rotation-alignment", out JsonElement alignment) && alignment.ValueKind == JsonValueKind.Array)
        {
            labels = labels.WithRotationAlignment(MapStyleExpression.Parse(alignment.GetRawText()));
        }
        else
        {
            labels = labels.WithRotationAlignment(String(layout, "text-rotation-alignment", "auto") switch
            {
                "auto" => MapSymbolRotationAlignment.Auto,
                "map" => MapSymbolRotationAlignment.Map,
                "viewport" => MapSymbolRotationAlignment.Viewport,
                "viewport-glyph" => MapSymbolRotationAlignment.ViewportGlyph,
                _ => throw new NotSupportedException("Unsupported text-rotation-alignment."),
            });
        }

        if (glyphFields)
        {
            string widthJson = paint.ValueKind != JsonValueKind.Undefined && paint.TryGetProperty("text-halo-width", out JsonElement fieldWidth) ? fieldWidth.GetRawText() : "0";
            string haloJson = paint.ValueKind != JsonValueKind.Undefined && paint.TryGetProperty("text-halo-color", out JsonElement fieldHalo) ? fieldHalo.GetRawText() : "\"#00000000\"";
            labels = labels.BindGlyphRuns(catalog.GlyphRuns!).WithSdfHalo(MapStyleExpression.Parse("[\"*\",2," + widthJson + "]"), MapStyleExpression.Parse(haloJson));
            if (paint.ValueKind != JsonValueKind.Undefined && paint.TryGetProperty("text-halo-blur", out JsonElement fieldBlur))
            {
                labels = labels.WithSdfHaloBlur(MapStyleExpression.Parse(fieldBlur.GetRawText()));
            }
        }

        return MapStyleLayer.Labels(sourceLayer, labels, rule);
    }

    private static MapStyleLayer FillAntialiasStyle(MapStyleLayer style, JsonElement paint)
    {
        if (paint.ValueKind != JsonValueKind.Undefined && paint.TryGetProperty("fill-rounded-corner-distance", out JsonElement corner))
        {
            style = corner.ValueKind switch
            {
                JsonValueKind.Number => style.WithFillRoundedCornerDistance(corner.GetDouble()),
                JsonValueKind.Array => style.WithFillRoundedCornerDistance(MapStyleExpression.Parse(corner.GetRawText())),
                _ => throw new NotSupportedException("Rounded fill distance requires meters or a camera expression."),
            };
        }

        if (paint.ValueKind == JsonValueKind.Undefined || !paint.TryGetProperty("fill-antialias", out JsonElement value))
        {
            return style;
        }

        return value.ValueKind switch
        {
            JsonValueKind.True => style.WithFillAntialias(true),
            JsonValueKind.False => style.WithFillAntialias(false),
            JsonValueKind.Array => style.WithFillAntialias(MapStyleExpression.Parse(value.GetRawText())),
            _ => throw new NotSupportedException("Fill antialias requires a boolean or camera expression."),
        };
    }

    private static MapStyleExpression? LinePolicyExpression(JsonElement layout, string name, bool supported)
    {
        if (!layout.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var expression = MapStyleExpression.Parse(value.GetRawText());
        if (!supported || !expression.IsFeatureConstant)
        {
            throw new NotSupportedException("Line layout expressions require their corresponding line placement and camera-only data.");
        }

        return expression;
    }

    private static MapLabelStyle LinePoliciesStyle(MapLabelStyle style, MapStyleExpression? spacing, MapStyleExpression? upright, MapStyleExpression? angle)
    {
        if (spacing is not null)
        {
            style = style.WithRepeatDistance(spacing);
        }

        if (upright is not null)
        {
            style = style.WithKeepUpright(upright);
        }

        return angle is null ? style : style.WithMaxAngle(angle);
    }

    private static MapLabelStyle VariableAnchorsStyle(MapLabelStyle style, JsonElement layout, float size)
    {
        bool paired = layout.TryGetProperty("text-variable-anchor-offset", out JsonElement values);
        if (!paired && !layout.TryGetProperty("text-variable-anchor", out values))
        {
            return style;
        }

        if (values.ValueKind != JsonValueKind.Array || values.GetArrayLength() == 0 || values.GetArrayLength() > (paired ? 18 : 9) || (paired && values.GetArrayLength() % 2 != 0))
        {
            throw new NotSupportedException("Variable anchors require one to nine literal entries.");
        }

        var anchors = new List<Vector2>();
        var offsets = new List<Vector2>();
        for (int index = 0; index < values.GetArrayLength(); index += paired ? 2 : 1)
        {
            anchors.Add(values[index].GetString() switch
            {
                "center" => new(0.5f, 0.5f),
                "left" => new(0, 0.5f),
                "right" => new(1, 0.5f),
                "top" => new(0.5f, 0),
                "bottom" => new(0.5f, 1),
                "top-left" => new(0, 0),
                "top-right" => new(1, 0),
                "bottom-left" => new(0, 1),
                "bottom-right" => new(1, 1),
                _ => throw new NotSupportedException("Unknown variable text anchor."),
            });
            if (paired)
            {
                JsonElement pair = values[index + 1];
                if (pair.ValueKind != JsonValueKind.Array || pair.GetArrayLength() != 2 || pair[0].ValueKind != JsonValueKind.Number || pair[1].ValueKind != JsonValueKind.Number)
                {
                    throw new NotSupportedException("Variable anchor offsets require literal em pairs.");
                }

                offsets.Add(new(pair[0].GetSingle() * size, pair[1].GetSingle() * size));
            }
        }

        return style.WithVariableAnchors(anchors, paired ? offsets : null);
    }

    private static MapLabelStyle TextOffsetStyle(MapLabelStyle style, MapStyleExpression? expression, float multiplier, bool radial, Vector2 literal)
    {
        if (style.Placement != MapLabelPlacement.AlongLine)
        {
            return PointOffsetStyle(style, expression, multiplier, radial);
        }

        if (radial)
        {
            throw new NotSupportedException("Curved-line radial offsets are not supported.");
        }

        return expression is null ? style.WithLineOffset(literal) : style.WithLineOffset(expression, multiplier);
    }

    private static MapLabelStyle PointOffsetStyle(MapLabelStyle style, MapStyleExpression? expression, float multiplier, bool radial)
        => expression is null ? style : style.WithPointOffsetExpression(expression, multiplier, radial);

    private static MapStyleExpression? OptionalExpression(JsonElement layout, string name)
    {
        if (layout.ValueKind == JsonValueKind.Undefined || !layout.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var expression = MapStyleExpression.Parse(value.GetRawText());
        if (!expression.IsFeatureConstant)
        {
            throw new NotSupportedException("Optional-member flags must be camera-only.");
        }

        return expression;
    }

    private static bool OptionalFlag(JsonElement layout, string name)
    {
        if (layout.ValueKind == JsonValueKind.Undefined || !layout.TryGetProperty(name, out JsonElement value))
        {
            return false;
        }

        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Array => false,
            _ => throw new NotSupportedException(name + " requires a boolean or camera expression."),
        };
    }

    private static bool SymbolAvoidEdges(JsonElement layout)
    {
        if (layout.ValueKind == JsonValueKind.Undefined || !layout.TryGetProperty("symbol-avoid-edges", out JsonElement value))
        {
            return false;
        }

        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Array => false,
            _ => throw new NotSupportedException("symbol-avoid-edges requires a boolean or camera expression."),
        };
    }

    private static bool IgnorePlacement(JsonElement layout, string prefix) => PlacementBoolean(layout, prefix + "-ignore-placement");

    private static bool PlacementBoolean(JsonElement layout, string property)
    {
        if (layout.ValueKind == JsonValueKind.Undefined || !layout.TryGetProperty(property, out JsonElement value) || value.ValueKind == JsonValueKind.Array)
        {
            return false;
        }

        return value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean()
            : throw new NotSupportedException(property + " requires a boolean or camera expression.");
    }

    private static MapStyleLayer Symbol(string sourceLayer, JsonElement layout, JsonElement paint, MapStyleRule rule, IReadOnlyDictionary<string, TextLayout2D>? icons, IReadOnlyDictionary<string, MapPreparedSprite>? rasters, bool forceCatalog = false)
    {
        Check(layout, "visibility", "symbol-sort-key", "symbol-z-order", "symbol-avoid-edges", "symbol-placement", "icon-text-fit", "icon-text-fit-padding", "icon-image", "icon-offset", "icon-anchor", "icon-padding", "icon-allow-overlap", "icon-overlap", "icon-optional", "icon-ignore-placement", "icon-size", "icon-rotate", "icon-rotation-alignment", "icon-keep-upright", "symbol-spacing", "icon-pitch-alignment");
        (MapIconTextFit Mode, Vector4 Padding, MapStyleExpression? ModeExpression, MapStyleExpression? PaddingExpression) fit = IconFit(layout);
        if (fit.Mode != MapIconTextFit.None || fit.ModeExpression is not null || fit.PaddingExpression is not null)
        {
            throw new NotSupportedException("Icon fitting requires a paired text field.");
        }

        _ = OptionalFlag(layout, "icon-optional");
        Check(paint, "icon-translate", "icon-translate-anchor", "icon-color", "icon-opacity", "icon-halo-color", "icon-halo-width", "icon-halo-blur");
        if ((icons is null && rasters is null) || layout.ValueKind == JsonValueKind.Undefined || !layout.TryGetProperty("icon-image", out JsonElement image))
        {
            throw new NotSupportedException("icon-image requires an application-prepared icon catalog.");
        }

        if (image.ValueKind == JsonValueKind.String)
        {
            string name = image.GetString()!;
            if (string.IsNullOrWhiteSpace(name) || name.Contains('{') || !(icons?.ContainsKey(name) ?? rasters!.ContainsKey(name)))
            {
                throw new NotSupportedException("Literal icon-image must name a prepared vector snapshot.");
            }
        }

        MapStyleExpression selector = MapLibreDynamicPaint.ParsePatternPolicy("icon-image", image);
        Vector2 offset = default;
        MapStyleExpression? offsetExpression = null;
        if (layout.ValueKind != JsonValueKind.Undefined && layout.TryGetProperty("icon-offset", out JsonElement pair))
        {
            if (pair.ValueKind == JsonValueKind.Array && pair.GetArrayLength() > 0 && pair[0].ValueKind == JsonValueKind.String)
            {
                offsetExpression = MapStyleExpression.Parse(pair.GetRawText());
            }
            else
            {
                if (pair.ValueKind != JsonValueKind.Array || pair.GetArrayLength() != 2 ||
                    pair[0].ValueKind != JsonValueKind.Number || pair[1].ValueKind != JsonValueKind.Number ||
                    !pair[0].TryGetSingle(out float x) || !pair[1].TryGetSingle(out float y) ||
                    !float.IsFinite(x) || !float.IsFinite(y))
                {
                    throw new NotSupportedException("icon-offset requires two finite logical-pixel numbers.");
                }

                offset = new(x, y);
            }
        }

        (float ax, float ay) = String(layout, "icon-anchor", "center") switch
        {
            "center" => (0.5f, 0.5f),
            "left" => (0f, 0.5f),
            "right" => (1f, 0.5f),
            "top" => (0.5f, 0f),
            "bottom" => (0.5f, 1f),
            "top-left" => (0f, 0f),
            "top-right" => (1f, 0f),
            "bottom-left" => (0f, 1f),
            "bottom-right" => (1f, 1f),
            _ => throw new NotSupportedException("Unsupported icon-anchor."),
        };
        bool overlap = PlacementBoolean(layout, "icon-allow-overlap");

        (Vector2 screenTranslation, MapStyleExpression? screenExpression) = Translation(paint, "icon");
        MapStyleExpression? scaleExpression = layout.TryGetProperty("icon-size", out JsonElement sizeValue) && sizeValue.ValueKind == JsonValueKind.Array
            ? MapStyleExpression.Parse(sizeValue.GetRawText()) : null;
        float scale = scaleExpression is null ? (float)Number(layout, "icon-size", 1) : 1;
        (float rotation, MapStyleExpression? rotationExpression) = Rotation(layout, "icon-rotate");
        if (!float.IsFinite(rotation) || !float.IsFinite(scale))
        {
            throw new NotSupportedException("icon-size and icon-rotate must be finite.");
        }

        bool painted = paint.ValueKind != JsonValueKind.Undefined && paint.EnumerateObject().Any(property => property.Name is "icon-color" or "icon-opacity" or "icon-halo-color" or "icon-halo-width");
        if (rasters is not null)
        {
            MapStyleExpression? rasterOpacity = paint.ValueKind != JsonValueKind.Undefined && paint.TryGetProperty("icon-opacity", out JsonElement alpha)
                ? MapStyleExpression.Parse(alpha.GetRawText()) : null;
            var rasterStyle = MapLabelStyle.RasterIcons(rasters, selector, offset, new Vector2(ax, ay), !overlap, InitialCollisionPadding(layout, "icon"), pointScale: scale, pointRotation: rotation, ignorePlacement: IgnorePlacement(layout, "icon"), screenTranslation: screenTranslation, screenTranslationExpression: screenExpression, pointRotationExpression: rotationExpression, pointScaleExpression: scaleExpression, opacityExpression: rasterOpacity);
            if (paint.ValueKind != JsonValueKind.Undefined && paint.TryGetProperty("icon-color", out JsonElement rasterColor))
            {
                rasterStyle = rasterStyle.WithSdfColor(MapStyleExpression.Parse(rasterColor.GetRawText()));
            }

            if (paint.ValueKind != JsonValueKind.Undefined && (paint.TryGetProperty("icon-halo-width", out _) || paint.TryGetProperty("icon-halo-color", out _) || paint.TryGetProperty("icon-halo-blur", out _)))
            {
                JsonNode radius = paint.TryGetProperty("icon-halo-width", out JsonElement sdfHaloWidth) ? JsonNode.Parse(sdfHaloWidth.GetRawText())! : JsonValue.Create(0)!;
                var strokeWidth = MapStyleExpression.Parse(new JsonArray("*", radius, 2).ToJsonString());
                var haloColor = MapStyleExpression.Parse(paint.TryGetProperty("icon-halo-color", out JsonElement sdfHaloColor) ? sdfHaloColor.GetRawText() : "\"#00000000\"");
                rasterStyle = rasterStyle.WithSdfHalo(strokeWidth, haloColor);
            }

            if (paint.ValueKind != JsonValueKind.Undefined && paint.TryGetProperty("icon-halo-blur", out JsonElement sdfHaloBlur))
            {
                rasterStyle = rasterStyle.WithSdfHaloBlur(MapStyleExpression.Parse(sdfHaloBlur.GetRawText()));
            }

            return MapStyleLayer.Labels(sourceLayer, PointOffsetStyle(rasterStyle, offsetExpression, 1, false), rule);
        }

        if (paint.ValueKind != JsonValueKind.Undefined && paint.TryGetProperty("icon-halo-blur", out _))
        {
            throw new NotSupportedException("Vector icon halo blur is not implemented.");
        }

        if (painted)
        {
            if (!paint.TryGetProperty("icon-color", out JsonElement iconColor))
            {
                throw new NotSupportedException("Prepared vector icon paint currently requires explicit icon-color (mask tint).");
            }

            var colorExpression = MapStyleExpression.Parse(iconColor.GetRawText());
            var opacityExpression = MapStyleExpression.Parse(paint.TryGetProperty("icon-opacity", out JsonElement iconOpacity) ? iconOpacity.GetRawText() : "1");
            var haloColorExpression = MapStyleExpression.Parse(paint.TryGetProperty("icon-halo-color", out JsonElement haloColor) ? haloColor.GetRawText() : "\"#00000000\"");
            MapStyleExpression? haloWidthExpression = null;
            if (paint.TryGetProperty("icon-halo-width", out JsonElement halo))
            {
                // Resolve logical width independently of static or camera icon scale.
                haloWidthExpression = MapStyleExpression.Parse(new JsonArray("*", JsonNode.Parse(halo.GetRawText()), 2).ToJsonString());
            }

            return MapStyleLayer.Labels(sourceLayer, PointOffsetStyle(MapLabelStyle.Icons(icons!, selector, offset, new Vector2(ax, ay), !overlap, InitialCollisionPadding(layout, "icon"), pointScale: scale, pointRotation: rotation, ignorePlacement: IgnorePlacement(layout, "icon"), screenTranslation: screenTranslation, screenTranslationExpression: screenExpression, pointRotationExpression: rotationExpression, pointScaleExpression: scaleExpression, colorExpression: colorExpression, haloColorExpression: haloColorExpression, opacityExpression: opacityExpression, haloWidthExpression: haloWidthExpression), offsetExpression, 1, false), rule);
        }

        if (image.ValueKind == JsonValueKind.String && offsetExpression is null && !forceCatalog)
        {
            TextLayout2D icon = icons![image.GetString()!];
            Rect2D bounds = icon.Bounds;
            Vector2 origin = offset - new Vector2(bounds.X + (bounds.Width * ax), bounds.Y + (bounds.Height * ay));
            return MapStyleLayer.Symbols(sourceLayer, icon, origin, !overlap, rule, InitialCollisionPadding(layout, "icon"), scale, rotation, IgnorePlacement(layout, "icon"), screenTranslation, screenExpression, rotationExpression, scaleExpression);
        }

        return MapStyleLayer.Labels(sourceLayer, PointOffsetStyle(MapLabelStyle.Icons(icons!, selector, offset, new Vector2(ax, ay), !overlap, InitialCollisionPadding(layout, "icon"), pointScale: scale, pointRotation: rotation, ignorePlacement: IgnorePlacement(layout, "icon"), screenTranslation: screenTranslation, screenTranslationExpression: screenExpression, pointRotationExpression: rotationExpression, pointScaleExpression: scaleExpression), offsetExpression, 1, false), rule);
    }

    private static MapStyleLayer IconLineStyle(MapStyleLayer layer, JsonElement layout)
    {
        string placement = String(layout, "symbol-placement", "point");
        if (placement is not ("point" or "line" or "line-center"))
        {
            throw new NotSupportedException("Unsupported icon symbol-placement.");
        }

        MapLabelStyle labels = layer.Label!.AsIconOrientation();
        MapStyleExpression? spacing = LinePolicyExpression(layout, "symbol-spacing", placement == "line");
        MapStyleExpression? upright = LinePolicyExpression(layout, "icon-keep-upright", placement != "point");
        if (placement != "point")
        {
            float distance = spacing is null ? (float)Number(layout, "symbol-spacing", 250) : 250;
            if (!float.IsFinite(distance) || distance < 1)
            {
                throw new NotSupportedException("Icon spacing must be finite and at least one logical pixel.");
            }

            labels = labels.WithRigidLinePlacement(placement == "line" ? distance : 0, PlacementBoolean(layout, "icon-keep-upright"));
            labels = LinePoliciesStyle(labels, spacing, upright, null);
        }

        if (layout.TryGetProperty("icon-rotation-alignment", out JsonElement alignment) && alignment.ValueKind == JsonValueKind.Array)
        {
            labels = labels.WithRotationAlignment(MapStyleExpression.Parse(alignment.GetRawText()));
        }
        else
        {
            labels = labels.WithRotationAlignment(String(layout, "icon-rotation-alignment", "auto") switch
            {
                "auto" => MapSymbolRotationAlignment.Auto,
                "map" => MapSymbolRotationAlignment.Map,
                "viewport" => MapSymbolRotationAlignment.Viewport,
                _ => throw new NotSupportedException("Unsupported icon-rotation-alignment."),
            });
        }

        return layer.WithLabelPolicies(labels, layer.CompanionLabel);
    }

    private static (float Value, MapStyleExpression? Expression) Rotation(JsonElement layout, string property)
    {
        if (!layout.TryGetProperty(property, out JsonElement value))
        {
            return (0, null);
        }

        return value.ValueKind == JsonValueKind.Array
            ? (0, MapStyleExpression.Parse(value.GetRawText()))
            : (value.GetSingle(), null);
    }

    private static (Vector2 Offset, MapStyleExpression? Expression) Translation(JsonElement paint, string type)
    {
        string anchor = String(paint, type + "-translate-anchor", "map");
        if (anchor is not ("map" or "viewport"))
        {
            throw new NotSupportedException("Translation anchor must be map or viewport.");
        }

        if (paint.ValueKind == JsonValueKind.Undefined || !paint.TryGetProperty(type + "-translate", out JsonElement value))
        {
            return default;
        }

        if (value.ValueKind == JsonValueKind.Array && value.GetArrayLength() > 0 && value[0].ValueKind == JsonValueKind.String)
        {
            var expression = MapStyleExpression.Parse(value.GetRawText());
            if (!expression.IsFeatureConstant)
            {
                throw new NotSupportedException("Translation expressions cannot depend on feature data.");
            }

            return (default, expression);
        }

        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() != 2 ||
            value[0].ValueKind != JsonValueKind.Number || value[1].ValueKind != JsonValueKind.Number ||
            !value[0].TryGetSingle(out float x) || !value[1].TryGetSingle(out float y) ||
            !float.IsFinite(x) || !float.IsFinite(y))
        {
            throw new NotSupportedException("Translation requires two finite logical-pixel numbers.");
        }

        // Map and viewport axes coincide for the rotation-free MapCamera.
        return (new(x, y), null);
    }

    private static bool UsesZoom(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() == 0)
        {
            return false;
        }

        string? op = value[0].ValueKind == JsonValueKind.String ? value[0].GetString() : null;
        return op == "zoom" || (op != "literal" && value.EnumerateArray().Any(UsesZoom));
    }

    private static Func<MapTileFeature, double, bool> CompileFilter(JsonElement filter)
    {
        if (filter.GetRawText().Length > 65536)
        {
            throw new NotSupportedException("Filter character limit exceeded.");
        }

        int nodes = 0;
        return CompileFilterNode(filter, ref nodes);
    }

    private static Func<MapTileFeature, double, bool> CompileFilterNode(JsonElement filter, ref int nodes)
    {
        if (++nodes > 1024)
        {
            throw new NotSupportedException("Filter node limit exceeded.");
        }

        if (filter.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            bool constant = filter.GetBoolean();
            return (_, _) => constant;
        }

        if (filter.ValueKind != JsonValueKind.Array || filter.GetArrayLength() == 0 || filter[0].ValueKind != JsonValueKind.String)
        {
            throw new NotSupportedException("Expected a boolean filter expression.");
        }

        string op = filter[0].GetString()!;
        if (op is "all" or "any" or "none")
        {
            var children = new Func<MapTileFeature, double, bool>[filter.GetArrayLength() - 1];
            for (int i = 0; i < children.Length; i++)
            {
                children[i] = CompileFilterNode(filter[i + 1], ref nodes);
            }

            return (feature, zoom) => op == "all" ? children.All(child => child(feature, zoom))
                : op == "any" ? children.Any(child => child(feature, zoom)) : !children.Any(child => child(feature, zoom));
        }

        if (IsLegacyFilter(filter, op))
        {
            Func<MapTileFeature, bool> predicate = MapLibreStyleFilter.Compile(filter);
            return (feature, _) => predicate(feature);
        }

        var expression = MapStyleExpression.Parse(filter.GetRawText());
        return (feature, zoom) => expression.Evaluate(feature, zoom) is bool result
            ? result : throw new InvalidOperationException("Filter expression must evaluate to boolean.");
    }

    private static void Check(JsonElement value, params string[] allowed)
    {
        if (value.ValueKind == JsonValueKind.Undefined)
        {
            return;
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty property in value.EnumerateObject())
        {
            if (!names.Add(property.Name) || !allowed.Contains(property.Name, StringComparer.Ordinal))
            {
                throw new NotSupportedException($"Unsupported or duplicate property: {property.Name}.");
            }
        }
    }

    private static JsonElement Object(JsonElement value, string name)
        => value.TryGetProperty(name, out JsonElement result) ? result : default;

    private static string Text(JsonElement value, string name)
    {
        string? result = value.GetProperty(name).GetString();
        ArgumentException.ThrowIfNullOrWhiteSpace(result);
        return result;
    }

    private static string String(JsonElement value, string name, string fallback)
        => value.ValueKind != JsonValueKind.Undefined && value.TryGetProperty(name, out JsonElement result) ? result.GetString() ?? throw new NotSupportedException(name) : fallback;

    private static double Number(JsonElement value, string name, double fallback, bool allowNegative = false)
    {
        double result = value.ValueKind != JsonValueKind.Undefined && value.TryGetProperty(name, out JsonElement item) ? item.GetDouble() : fallback;
        if (!double.IsFinite(result) || (!allowNegative && result < 0))
        {
            throw new NotSupportedException($"Invalid literal number: {name}.");
        }

        return result;
    }

    private static SRgba<float> Color(JsonElement paint, string name, double opacity)
    {
        if (opacity > 1)
        {
            throw new NotSupportedException("Opacity must be between zero and one.");
        }

        string text = String(paint, name, "#000000");
        if (!MapStyleColor.TryParse(text, out SRgba<float> color))
        {
            throw new NotSupportedException($"Unsupported color: {text}.");
        }

        return new(color.R, color.G, color.B, color.A * (float)opacity);
    }
}
