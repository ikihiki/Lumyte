using System.Text.Json;
using System.Text.Json.Nodes;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Maps;

internal static class MapLibreDynamicPaint
{
    internal static JsonElement Prepare(JsonElement original, out Func<MapStyleLayer, MapTileFeature, double, MapStyleLayer?>? resolver)
    {
        if (original.GetProperty("type").GetString() == "symbol" ||
            (original.GetProperty("type").GetString() == "fill" && original.TryGetProperty("paint", out JsonElement fillPaint) && fillPaint.TryGetProperty("fill-pattern", out _)))
        {
            resolver = null;
            return original;
        }

        var expressions = new Dictionary<string, MapStyleExpression>(StringComparer.Ordinal);
        JsonObject node = JsonNode.Parse(original.GetRawText())!.AsObject();
        bool normalizedLineColor = false;
        if (node["type"]?.GetValue<string>() == "line" && node["paint"] is JsonObject linePaint
            && (linePaint.ContainsKey("line-pattern") || linePaint.ContainsKey("line-gradient")))
        {
            // Patterns and gradients replace line-color, including its alpha and any expression.
            linePaint["line-color"] = "#ffffff";
            normalizedLineColor = true;
        }

        foreach (string group in new[] { "paint", "layout" })
        {
            if (node[group] is not JsonObject properties)
            {
                continue;
            }

            foreach ((string key, JsonNode? value) in properties.ToArray())
            {
                if (key is "line-pattern" or "fill-layer-blend" or "line-layer-blend" or "fill-layer-opacity" or "line-layer-opacity" or "line-gradient" or "circle-pitch-alignment" or "circle-pitch-scale" or "fill-rounded-corner-distance" or "fill-antialias" or "circle-blur" or "visibility" or "line-gap-width" or "line-offset" or "fill-sort-key" or "line-sort-key" or "circle-sort-key" or "fill-translate" or "line-translate" or "circle-translate")
                {
                    continue;
                }

                JsonNode? expressionNode = Policy(key, value);
                if (expressionNode is not JsonArray array || array.Count == 0 || array[0] is not JsonValue first || !first.TryGetValue(out string? op))
                {
                    continue;
                }

                expressions.Add(key, MapStyleExpression.Parse(expressionNode.ToJsonString()));
                properties[key] = key switch
                {
                    "fill-color" or "line-color" or "circle-color" or "fill-outline-color" or "circle-stroke-color" => JsonValue.Create("#000000"),
                    "fill-opacity" or "line-opacity" or "circle-opacity" or "circle-stroke-opacity" => JsonValue.Create(1d),
                    "circle-stroke-width" => JsonValue.Create(1d),
                    "line-width" => JsonValue.Create(1d),
                    "line-blur" => JsonValue.Create(0d),
                    "circle-radius" => JsonValue.Create(5d),
                    "line-miter-limit" => JsonValue.Create(2d),
                    "line-round-limit" => JsonValue.Create(1.05d),
                    "line-cap" => JsonValue.Create("butt"),
                    "line-join" => JsonValue.Create("miter"),
                    "line-dasharray" => new JsonArray(1d, 1d),
                    _ => throw new NotSupportedException($"Expression-valued property is not implemented: {key} ({op})."),
                };
            }
        }

        if (expressions.Count == 0)
        {
            resolver = null;
            return normalizedLineColor ? ToElement(node) : original;
        }

        string type = node["type"]!.GetValue<string>();
        var paint = node["paint"] as JsonObject;

        // Preserve the unmultiplied literal color and opacity when only one is an expression.
        object literalColor = paint?[type + "-color"]?.GetValue<string>() ?? "#000000";
        string literalCircleStroke = paint?["circle-stroke-color"]?.GetValue<string>() ?? "#000000";
        double literalCircleWidth = paint?["circle-stroke-width"]?.GetValue<double>() ?? 0;
        double literalCircleOpacity = paint?["circle-stroke-opacity"]?.GetValue<double>() ?? 1;
        string? literalOutline = paint?["fill-outline-color"]?.GetValue<string>();
        double literalOpacity = paint?[type + "-opacity"]?.GetValue<double>() ?? 1;
        double literalWidth = paint?["line-width"]?.GetValue<double>() ?? 1;
        double[]? literalDash = paint?["line-dasharray"] is JsonArray dash ? dash.Select(item => item!.GetValue<double>()).ToArray() : null;
        resolver = (basis, feature, zoom) =>
        {
            object? Value(string key, object? fallback) => expressions.TryGetValue(key, out MapStyleExpression? expression) ? expression.Evaluate(feature, zoom) : fallback;
            double Number(string key, double fallback) => Value(key, fallback) is { } value ? MapStyleNumber.Require(value) : fallback;
            object? colorValue = Value(type + "-color", literalColor);
            SRgba<float> color = colorValue is SRgba<float> rgba ? rgba
                : colorValue is string text && MapStyleColor.TryParse(text, out SRgba<float> parsed) ? parsed : throw new InvalidOperationException("Expected color paint expression result.");
            double opacity = Number(type + "-opacity", literalOpacity);
            if (!double.IsFinite(opacity) || opacity < 0 || opacity > 1)
            {
                throw new InvalidOperationException("Opacity expression outside [0,1].");
            }

            color = new(color.R, color.G, color.B, color.A * (float)opacity);
            StrokeStyle2D? stroke = basis.Stroke;
            float? radius = basis.PointRadius;
            MapDashStyle? pattern = basis.Dash;
            if (type == "line")
            {
                float width = (float)Number("line-width", literalWidth);
                if (width == 0)
                {
                    return null;
                }

                double roundLimit = MapStyleNumber.Require(Value("line-round-limit", (double)stroke!.RoundLimit));
                if (!float.IsFinite((float)roundLimit) || roundLimit < 0)
                {
                    throw new InvalidOperationException("Line round limit must produce a finite nonnegative number.");
                }

                stroke = stroke! with
                {
                    RoundLimit = (float)roundLimit,
                    EdgeSoftness = (float)MapStyleNumber.Require(Value("line-blur", stroke!.EdgeSoftness)),
                    Width = width,
                    MiterLimit = (float)Number("line-miter-limit", stroke!.MiterLimit),
                    Cap = Value("line-cap", stroke.Cap.ToString().ToLowerInvariant()) switch
                    {
                        "butt" => LineCap2D.Butt,
                        "round" => LineCap2D.Round,
                        "square" => LineCap2D.Square,
                        _ => throw new InvalidOperationException("Invalid evaluated line-cap."),
                    },
                    Join = Value("line-join", stroke.Join.ToString().ToLowerInvariant()) switch
                    {
                        "miter" => LineJoin2D.Miter,
                        "round" => LineJoin2D.Round,
                        "bevel" => LineJoin2D.Bevel,
                        _ => throw new InvalidOperationException("Invalid evaluated line-join."),
                    },
                };
                if (expressions.ContainsKey("line-dasharray"))
                {
                    IReadOnlyList<object?> array = Value("line-dasharray", null) as IReadOnlyList<object?> ?? throw new InvalidOperationException("Expected dash array.");
                    pattern = new(array.Select(item => (float)MapStyleNumber.Require(item) * width).ToArray());
                }
                else if (literalDash is not null)
                {
                    pattern = new(literalDash.Select(item => (float)item * width).ToArray());
                }
            }

            float circleWidth = 0;
            SRgba<float>? circleColor = null;
            if (type == "circle")
            {
                circleWidth = (float)Number("circle-stroke-width", literalCircleWidth);
                object? value = Value("circle-stroke-color", literalCircleStroke);
                SRgba<float> selected = value is SRgba<float> directCircle ? directCircle
                    : value is string circleText && MapStyleColor.TryParse(circleText, out SRgba<float> parsedCircle) ? parsedCircle
                    : throw new InvalidOperationException("Expected circle stroke color.");
                double alpha = Number("circle-stroke-opacity", literalCircleOpacity);
                if (!double.IsFinite(alpha) || alpha < 0 || alpha > 1)
                {
                    throw new InvalidOperationException("Circle stroke opacity outside [0,1].");
                }

                circleColor = new(selected.R, selected.G, selected.B, selected.A * (float)alpha);
                radius = (float)Number("circle-radius", basis.PointRadius ?? 5);
                if (radius == 0 && circleWidth == 0)
                {
                    return null;
                }
            }

            SRgba<float>? outlineColor = null;
            if (type == "fill" && (literalOutline is not null || expressions.ContainsKey("fill-outline-color")))
            {
                object? value = Value("fill-outline-color", literalOutline);
                SRgba<float> outline = value is SRgba<float> direct ? direct
                    : value is string outlineText && MapStyleColor.TryParse(outlineText, out SRgba<float> parsedOutline) ? parsedOutline
                    : throw new InvalidOperationException("Expected outline color expression result.");
                outlineColor = new(outline.R, outline.G, outline.B, outline.A * (float)opacity);
            }

            return new(basis.SourceLayer, color, stroke, radius, basis.Rule, pattern, outlineColor: outlineColor, circleStrokeWidth: circleWidth, circleStrokeColor: circleColor, translation: basis.Translation, translationExpression: basis.TranslationExpression, lineOffset: basis.LineOffset, lineOffsetExpression: basis.LineOffsetExpression, lineGapWidth: basis.LineGapWidth, lineGapWidthExpression: basis.LineGapWidthExpression);
        };
        return ToElement(node);
    }

    internal static MapStyleExpression ParseNumericPolicy(string key, System.Text.Json.JsonElement value)
        => MapStyleExpression.Parse(Policy(key, JsonNode.Parse(value.GetRawText()))?.ToJsonString() ?? "null");

    internal static MapStyleExpression ParsePatternPolicy(string key, JsonElement value)
        => MapStyleExpression.ParseImageSelector(Policy(key, JsonNode.Parse(value.GetRawText()))?.ToJsonString() ?? "null");

    private static JsonElement ToElement(JsonObject node)
    {
        using var document = JsonDocument.Parse(node.ToJsonString());
        return document.RootElement.Clone();
    }

    private static JsonNode? Policy(string key, JsonNode? value)
    {
        if (value is not JsonObject function)
        {
            return value;
        }

        if (function["type"]?.GetValue<string>() == "identity")
        {
            return LegacyIdentity(key, function);
        }

        if (!function.ContainsKey("stops"))
        {
            return value;
        }

        return key is "fill-pattern" or "background-pattern" or "line-pattern" or "icon-image"
            ? LegacyPatternFunction(function)
            : LegacyFunction(function, key is "line-cap" or "line-join");
    }

    private static JsonArray LegacyIdentity(string key, JsonObject function)
    {
        if (function["property"] is not JsonValue property || !property.TryGetValue(out string? name) || string.IsNullOrWhiteSpace(name))
        {
            throw new NotSupportedException("Identity functions require a named feature property.");
        }

        if (key is "fill-pattern" or "background-pattern" or "line-pattern" or "icon-image" && function.ContainsKey("default") && function["default"] is null)
        {
            throw new NotSupportedException("Pattern identity defaults must be image names.");
        }

        var input = new JsonArray("get", name);
        JsonNode fallback = function["default"]?.DeepClone() ?? key switch
        {
            "fill-color" or "line-color" or "circle-color" or "fill-outline-color" or "circle-stroke-color" => JsonValue.Create("#000000")!,
            "circle-radius" => JsonValue.Create(5d)!,
            "circle-stroke-width" => JsonValue.Create(0d)!,
            "line-miter-limit" => JsonValue.Create(2d)!,
            "line-round-limit" => JsonValue.Create(1.05d)!,
            "line-cap" => JsonValue.Create("butt")!,
            "line-join" => JsonValue.Create("miter")!,
            "fill-pattern" or "background-pattern" or "line-pattern" or "icon-image" => JsonValue.Create(string.Empty)!,
            "background-opacity" or "fill-opacity" or "line-opacity" or "circle-opacity" or "circle-stroke-opacity" or "line-width" => JsonValue.Create(1d)!,
            _ => throw new NotSupportedException($"Identity function is not implemented for {key}."),
        };

        if (key is "fill-pattern" or "background-pattern" or "line-pattern" or "icon-image")
        {
            if (name.Length > 1024 || fallback is not JsonValue text || !text.TryGetValue(out string? imageName) || imageName.Length > 513)
            {
                throw new NotSupportedException("Pattern identity defaults must be image names.");
            }

            return new JsonArray("string", input, fallback);
        }

        if (key.EndsWith("-color", StringComparison.Ordinal))
        {
            return new JsonArray("to-color", input, fallback);
        }

        string[]? choices = key == "line-cap" ? ["butt", "round", "square"] : key == "line-join" ? ["miter", "round", "bevel"] : null;
        if (choices is not null)
        {
            var match = new JsonArray("match", input);
            foreach (string choice in choices)
            {
                match.Add((JsonNode?)JsonValue.Create(choice));
                match.Add((JsonNode?)JsonValue.Create(choice));
            }

            match.Add(fallback);
            return match;
        }

        return new JsonArray("number", input, fallback);
    }

    private static JsonNode LegacyOutput(JsonNode value) => value is JsonArray ? new JsonArray("literal", value.DeepClone()) : value.DeepClone();

    private static JsonArray LegacyComposite(JsonObject function, JsonArray stops, bool discrete = false)
    {
        if (function["property"] is not JsonValue)
        {
            throw new NotSupportedException("Composite functions require a feature property.");
        }

        var groups = new List<(double Zoom, JsonArray Stops)>();
        foreach (JsonNode? stop in stops)
        {
            if (stop is not JsonArray pair || pair.Count != 2 || pair[0] is not JsonObject key ||
                key["zoom"] is not JsonValue zoomValue || !zoomValue.TryGetValue(out double zoom) ||
                !double.IsFinite(zoom) || zoom < 0 || zoom > 24 ||
                key["value"] is not JsonValue || pair[1] is null)
            {
                throw new NotSupportedException("Composite stops require finite zoom/value keys and outputs.");
            }

            if (groups.Count == 0 || zoom != groups[^1].Zoom)
            {
                if (groups.Count > 0 && zoom <= groups[^1].Zoom)
                {
                    throw new NotSupportedException("Composite zoom groups must be strictly increasing.");
                }

                groups.Add((zoom, new JsonArray()));
            }

            groups[^1].Stops.Add((JsonNode)new JsonArray(key["value"]!.DeepClone(), pair[1]!.DeepClone()));
        }

        JsonArray Inner(JsonArray values)
        {
            // Do not clone the entire original stops table once per zoom group.
            var inner = new JsonObject();
            foreach (string key in new[] { "type", "property", "default", "base" })
            {
                if (function[key] is { } value)
                {
                    inner[key] = value.DeepClone();
                }
            }

            inner["stops"] = values.DeepClone();
            return LegacyFunction(inner, discrete);
        }

        if (groups.Count == 1)
        {
            return Inner(groups[0].Stops);
        }

        if (discrete)
        {
            var step = new JsonArray("step", new JsonArray("zoom"), Inner(groups[0].Stops));
            foreach ((double zoom, JsonArray values) in groups.Skip(1))
            {
                step.Add((JsonNode?)JsonValue.Create(zoom));
                step.Add((JsonNode)Inner(values));
            }

            return step;
        }

        var result = new JsonArray("interpolate", new JsonArray("exponential", function["base"]?.DeepClone() ?? JsonValue.Create(1d)), new JsonArray("zoom"));
        foreach ((double zoom, JsonArray values) in groups)
        {
            result.Add((JsonNode?)JsonValue.Create(zoom));
            result.Add((JsonNode)Inner(values));
        }

        return result;
    }

    private static JsonArray LegacyPatternFunction(JsonObject function)
    {
        string type = function["type"]?.GetValue<string>() ?? "exponential";
        if (type is not ("interval" or "categorical" or "exponential") ||
            (function["property"] is { } property && (property is not JsonValue key || !key.TryGetValue(out string? name) || name.Length is 0 or > 1024)) ||
            (function["base"] is { } basis && (basis is not JsonValue number || !number.TryGetValue(out double value) || !double.IsFinite(value) || value <= 0)))
        {
            throw new NotSupportedException("Invalid bounded image function settings.");
        }

        if (function["stops"] is not JsonArray stops || stops.Count is 0 or > 4096)
        {
            throw new NotSupportedException("Pattern functions require bounded nonempty stops.");
        }

        foreach (JsonNode? stop in stops)
        {
            if (stop is not JsonArray pair || pair.Count != 2 || pair[1] is not JsonValue output || !output.TryGetValue(out string? imageName) || imageName.Length > 513)
            {
                throw new NotSupportedException("Pattern stops must produce image names.");
            }
        }

        if (function.ContainsKey("default") && (function["default"] is not JsonValue text || !text.TryGetValue(out string? defaultName) || defaultName.Length > 513))
        {
            throw new NotSupportedException("Pattern defaults must be image names.");
        }

        function["default"] ??= JsonValue.Create(string.Empty);
        return LegacyFunction(function, true);
    }

    private static JsonArray LegacyFunction(JsonObject function, bool discrete = false)
    {
        string type = function["type"]?.GetValue<string>() ?? "exponential";
        if (discrete && type == "exponential")
        {
            // Image names and line enums change discretely at stops.
            type = "interval";
        }

        JsonArray input = function["property"] is JsonValue property ? new("get", property.DeepClone()) : new("zoom");
        if (function["stops"] is not JsonArray stops || stops.Count == 0)
        {
            throw new NotSupportedException("Legacy functions require nonempty stops.");
        }

        if (stops[0] is JsonArray firstPair && firstPair.Count == 2 && firstPair[0] is JsonObject)
        {
            return LegacyComposite(function, stops, discrete);
        }

        foreach (JsonNode? stop in stops)
        {
            if (stop is not JsonArray pair || pair.Count != 2 || pair[0] is not JsonValue || pair[1] is null)
            {
                throw new NotSupportedException("Legacy stops require scalar-input/output pairs; composite functions are not implemented.");
            }
        }

        if (type is "interval" or "exponential")
        {
            double previous = double.NegativeInfinity;
            foreach (JsonNode? stop in stops)
            {
                if (stop![0] is not JsonValue key || !key.TryGetValue(out double number) || !double.IsFinite(number) || number <= previous)
                {
                    throw new NotSupportedException("Numeric legacy stop inputs must be finite and strictly increasing.");
                }

                previous = number;
            }
        }

        if (type == "categorical")
        {
            var match = new JsonArray("match", input);
            foreach (JsonNode? stop in stops)
            {
                match.Add(stop![0]!.DeepClone());
                match.Add(LegacyOutput(stop[1]!));
            }

            match.Add(LegacyOutput(function["default"] ?? stops[0]![1]!));
            return match;
        }

        JsonArray WithDefault(JsonArray expression) =>
            function["property"] is JsonValue && function["default"] is { } fallback
                ? new JsonArray("case", new JsonArray("==", new JsonArray("typeof", input.DeepClone()), "number"), expression, LegacyOutput(fallback))
                : expression;

        if (type == "interval")
        {
            var step = new JsonArray("step", input, LegacyOutput(stops[0]![1]!));
            foreach (JsonNode? stop in stops.Skip(1))
            {
                step.Add(stop![0]!.DeepClone());
                step.Add(LegacyOutput(stop[1]!));
            }

            return WithDefault(step);
        }

        if (type == "exponential" && stops.Count == 1)
        {
            return WithDefault(new JsonArray("literal", stops[0]![1]!.DeepClone()));
        }

        if (type != "exponential")
        {
            throw new NotSupportedException("Unsupported legacy function type or stop count.");
        }

        var interpolate = new JsonArray("interpolate", new JsonArray("exponential", function["base"]?.DeepClone() ?? JsonValue.Create(1d)), input);
        foreach (JsonNode? stop in stops)
        {
            interpolate.Add(stop![0]!.DeepClone());
            interpolate.Add(LegacyOutput(stop[1]!));
        }

        return WithDefault(interpolate);
    }
}
