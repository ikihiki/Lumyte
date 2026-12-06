using System.Globalization;
using System.Text.Json;
using Lumyte.Mathematics;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Maps;

/// <summary>A bounded, immutable MapLibre expression compiled outside frame recording.</summary>
public sealed partial class MapStyleExpression
{
    private static readonly MapTileFeature _lineFeature = new(null, MapGeometryType.LineString, [], []);

    private readonly Func<Evaluation, object?> _evaluate;
    private readonly IReadOnlySet<string>? _availableImages;

    private MapStyleExpression(Func<Evaluation, object?> evaluate, bool isFeatureConstant, bool isLineProgressOnly, bool hasImageExpressions = false, IReadOnlySet<string>? availableImages = null)
    {
        _evaluate = evaluate;
        IsFeatureConstant = isFeatureConstant;
        IsLineProgressOnly = isLineProgressOnly;
        HasImageExpressions = hasImageExpressions;
        _availableImages = availableImages;
    }

    /// <summary>Gets a value indicating whether the expression can be evaluated without feature data.</summary>
    public bool IsFeatureConstant { get; }

    /// <summary>Gets a value indicating whether evaluation uses only constants and optional line-progress, not camera/feature state.</summary>
    public bool IsLineProgressOnly { get; }

    /// <summary>Gets a value indicating whether the expression explicitly uses prepared image availability.</summary>
    public bool HasImageExpressions { get; }

    /// <summary>Compiles a selector with explicitly enabled image/coalesce availability semantics.</summary>
    /// <param name="json">Bounded expression JSON; no image loading or acquisition occurs.</param>
    /// <returns>A selector with an initially empty available-image snapshot.</returns>
    public static MapStyleExpression ParseImageSelector(string json) => ParseTypedImageSelector(json);

    /// <summary>Compiles supported expression syntax, rejecting unknown operators before recording.</summary>
    /// <param name="json">Expression JSON, at most 64 KiB characters, 1024 nodes and depth 32.</param>
    /// <returns>An immutable expression independent of the JSON document.</returns>
    public static MapStyleExpression Parse(string json) => ParseCore(json, false);

    /// <summary>Compiles a pure color-gradient expression with explicitly enabled source line-progress syntax.</summary>
    /// <param name="json">Bounded expression JSON; camera/feature dependencies are rejected.</param>
    /// <returns>An immutable expression requiring explicit progress evaluation.</returns>
    public static MapStyleExpression ParseLineGradient(string json) => ParseCore(json, true);

    /// <summary>Copies a selector with a bounded immutable snapshot of prepared image names.</summary>
    /// <param name="names">At most4096 enumerated names, each1..513 characters, copied outside Record.</param>
    /// <returns>An independent context; later caller collection changes cannot affect selection.</returns>
    public MapStyleExpression WithAvailableImages(IEnumerable<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        var copy = new HashSet<string>(StringComparer.Ordinal);
        int count = 0;
        foreach (string name in names)
        {
            if (++count > 4096 || string.IsNullOrEmpty(name) || name.Length > 513)
            {
                throw new ArgumentException("Available image name snapshot exceeds capacity.", nameof(names));
            }

            copy.Add(name);
        }

        return new(_evaluate, IsFeatureConstant, IsLineProgressOnly, HasImageExpressions, copy);
    }

    /// <summary>Evaluates against immutable feature data and a finite camera zoom.</summary>
    /// <param name="feature">Feature data; missing properties evaluate to null.</param>
    /// <param name="zoom">Continuous camera zoom.</param>
    /// <returns>A scalar, color, immutable array or explicitly enabled resolved-image value.</returns>
    public object? Evaluate(MapTileFeature feature, double zoom)
    {
        ArgumentNullException.ThrowIfNull(feature);
        if (!double.IsFinite(zoom))
        {
            throw new ArgumentOutOfRangeException(nameof(zoom));
        }

        return _evaluate(new Evaluation(feature, zoom, availableImages: _availableImages));
    }

    /// <summary>Evaluates a pure line-gradient expression under an explicit bounded progress context.</summary>
    /// <param name="progress">Original source fraction in [0,1], not implicitly camera or tile-local progress.</param>
    /// <returns>A value with the same execution/string limits as ordinary evaluation.</returns>
    public object? EvaluateLineProgress(double progress)
    {
        if (!double.IsFinite(progress) || progress < 0 || progress > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(progress));
        }

        if (!IsLineProgressOnly)
        {
            throw new NotSupportedException("Line gradients may depend only on source line-progress and constants.");
        }

        return _evaluate(new Evaluation(_lineFeature, 0, progress));
    }

    internal object? EvaluatePreparation(MapTileFeature feature, double zoom, ref int remainingNodes, ref int remainingStringCharacters)
    {
        ArgumentNullException.ThrowIfNull(feature);
        if (!double.IsFinite(zoom) || remainingNodes <= 0)
        {
            throw new InvalidOperationException("Text demand evaluation budget or zoom is invalid.");
        }

        int allowance = Math.Min(8192, remainingNodes);
        var strings = new LineProgressBudget { StringCharacters = remainingStringCharacters };
        var context = new Evaluation(feature, zoom, progressBudget: strings, availableImages: _availableImages) { Remaining = allowance, RemainingCollectionBytes = 65536 };
        try
        {
            return _evaluate(context);
        }
        finally
        {
            remainingNodes -= allowance - Math.Max(0, context.Remaining);
            remainingStringCharacters = Math.Max(0, strings.StringCharacters);
        }
    }

    internal string ResolveImageName(MapTileFeature feature, double zoom) => Evaluate(feature, zoom) switch
    {
        string name => name,
        MapStyleResolvedImage image => image.Name,
        null when HasImageExpressions => string.Empty,
        _ => throw new InvalidOperationException("Image selector must produce an image name."),
    };

    internal object?[] EvaluateLineProgressSamples(CancellationToken stop)
    {
        if (!IsLineProgressOnly)
        {
            throw new NotSupportedException("Line gradient samples require a pure progress expression.");
        }

        stop.ThrowIfCancellationRequested();
        var budget = new LineProgressBudget();
        int remaining = 65536;
        object?[] values = new object?[65];
        for (int index = 0; index < values.Length; index++)
        {
            stop.ThrowIfCancellationRequested();
            int allowance = Math.Min(8192, remaining);
            var context = new Evaluation(_lineFeature, 0, index / 64d, budget) { Remaining = allowance };
            values[index] = _evaluate(context);
            remaining -= allowance - context.Remaining;
        }

        stop.ThrowIfCancellationRequested();
        return values;
    }

    private static MapStyleExpression ParseCore(string json, bool allowLineProgress, bool allowImages = false)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (json.Length > 65536)
        {
            throw new ArgumentException("Expression character limit exceeded.", nameof(json));
        }

        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 32 });
        if ((!allowLineProgress && ContainsLineProgress(document.RootElement)) || (allowLineProgress && !LineProgressOnly(document.RootElement)))
        {
            throw new NotSupportedException("line-progress syntax is restricted to pure explicitly compiled line gradients.");
        }

        bool images = ContainsOperator(document.RootElement, "image");
        if (images && !allowImages)
        {
            throw new NotSupportedException("Image availability syntax requires an explicitly compiled image selector.");
        }

        int nodes = 0;
        return new(Compile(document.RootElement, ref nodes), FeatureConstant(document.RootElement), LineProgressOnly(document.RootElement), images);
    }

    private static bool ContainsLineProgress(JsonElement value) => ContainsOperator(value, "line-progress");

    private static bool ContainsOperator(JsonElement value, string op)
    {
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() == 0 || value[0].ValueKind != JsonValueKind.String || value[0].GetString() == "literal")
        {
            return false;
        }

        if (value[0].GetString() == "number-format" && value.GetArrayLength() == 3 && value[2].ValueKind == JsonValueKind.Object &&
            value[2].EnumerateObject().Any(option => ContainsOperator(option.Value, op)))
        {
            return true;
        }

        if (value[0].GetString() == op)
        {
            return true;
        }

        for (int index = 1; index < value.GetArrayLength(); index++)
        {
            if (value[0].GetString() == "match" && index % 2 == 0 && index < value.GetArrayLength() - 1)
            {
                continue;
            }

            if (ContainsOperator(value[index], op))
            {
                return true;
            }
        }

        return false;
    }

    private static bool LineProgressOnly(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() == 0 || value[0].ValueKind != JsonValueKind.String)
        {
            return true;
        }

        string? op = value[0].GetString();
        if (op == "literal")
        {
            return true;
        }

        if (op == "number-format" && value.GetArrayLength() == 3 && value[2].ValueKind == JsonValueKind.Object)
        {
            return LineProgressOnly(value[1]) && value[2].EnumerateObject().All(option => LineProgressOnly(option.Value));
        }

        if (op is "image" or "zoom" or "get" or "has" or "id" or "geometry-type" or "properties")
        {
            return false;
        }

        for (int index = 1; index < value.GetArrayLength(); index++)
        {
            // Match labels are literal arrays, never expression contexts.
            if (op == "match" && index % 2 == 0 && index < value.GetArrayLength() - 1)
            {
                continue;
            }

            if (!LineProgressOnly(value[index]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool FeatureConstant(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() == 0 || value[0].ValueKind != JsonValueKind.String)
        {
            return true;
        }

        string? op = value[0].GetString();
        if (op == "literal")
        {
            return true;
        }

        if (op == "number-format" && value.GetArrayLength() == 3 && value[2].ValueKind == JsonValueKind.Object)
        {
            return FeatureConstant(value[1]) && value[2].EnumerateObject().All(option => FeatureConstant(option.Value));
        }

        return (op is not ("get" or "has" or "id" or "geometry-type" or "line-progress" or "properties") || (op is "get" or "has" && value.GetArrayLength() == 3)) && value.EnumerateArray().Skip(1).All(FeatureConstant);
    }

    private static Func<Evaluation, object?> Compile(JsonElement value, ref int nodes, Dictionary<string, Func<Evaluation, object?>>? variables = null)
    {
        Func<Evaluation, object?> compiled = CompileCore(value, ref nodes, variables);
        return context =>
        {
            if (--context.Remaining < 0)
            {
                throw new InvalidOperationException("Expression evaluation budget exceeded.");
            }

            object? result = compiled(context);
            if (result is string text)
            {
                Bounded(text);
                if (context.ProgressBudget is { } budget && (budget.StringCharacters -= text.Length) < 0)
                {
                    throw new InvalidOperationException("Expression cumulative string budget exceeded.");
                }
            }

            return result;
        };
    }

    private static Func<Evaluation, object?> CompileCore(JsonElement value, ref int nodes, Dictionary<string, Func<Evaluation, object?>>? variables)
    {
        if (++nodes > 1024)
        {
            throw new NotSupportedException("Expression node limit exceeded.");
        }

        if (value.ValueKind != JsonValueKind.Array)
        {
            object? scalar = Literal(value);
            return _ => scalar;
        }

        if (value.GetArrayLength() == 0 || value[0].ValueKind != JsonValueKind.String)
        {
            throw new NotSupportedException("Expression arrays require an operator; wrap data arrays in literal.");
        }

        string op = value[0].GetString()!;
        if (op == "number-format")
        {
            return CompileNumberFormat(value, ref nodes, variables);
        }

        if (op == "var")
        {
            Require(value.GetArrayLength() == 2 && value[1].ValueKind == JsonValueKind.String, op);
            string name = value[1].GetString()!;
            return variables is not null && variables.TryGetValue(name, out Func<Evaluation, object?>? variable)
                ? variable : throw new NotSupportedException($"Unbound variable: {name}.");
        }

        if (op == "let")
        {
            Require(value.GetArrayLength() >= 4 && value.GetArrayLength() % 2 == 0, op);
            Dictionary<string, Func<Evaluation, object?>> scope = variables is null ? new Dictionary<string, Func<Evaluation, object?>>(StringComparer.Ordinal) : new(variables, StringComparer.Ordinal);
            for (int i = 1; i < value.GetArrayLength() - 1; i += 2)
            {
                Require(value[i].ValueKind == JsonValueKind.String, op);
                string name = value[i].GetString()!;
                scope[name] = Compile(value[i + 1], ref nodes, scope);
            }

            return Compile(value[value.GetArrayLength() - 1], ref nodes, scope);
        }

        if (op == "literal")
        {
            Require(value.GetArrayLength() == 2, op);
            object? literal = Literal(value[1]);
            return _ => literal;
        }

        if (op == "array")
        {
            int start = 1;
            string? itemType = null;
            int? length = null;
            if (value.GetArrayLength() > 2)
            {
                Require(value[1].ValueKind == JsonValueKind.String, op);
                itemType = value[1].GetString();
                Require(itemType is "string" or "number" or "boolean", op);
                start++;
            }

            if (value.GetArrayLength() > 3)
            {
                if (value[2].ValueKind != JsonValueKind.Null)
                {
                    Require(value[2].ValueKind == JsonValueKind.Number && value[2].TryGetInt32(out int count) && count >= 0 && count <= 4096, op);
                    length = value[2].GetInt32();
                }

                start++;
            }

            Require(value.GetArrayLength() > start, op);
            var inputs = new Func<Evaluation, object?>[value.GetArrayLength() - start];
            for (int i = start; i < value.GetArrayLength(); i++)
            {
                inputs[i - start] = Compile(value[i], ref nodes, variables);
            }

            return context =>
            {
                foreach (Func<Evaluation, object?> input in inputs)
                {
                    if (input(context) is not IReadOnlyList<object?> array || (length.HasValue && length.Value != array.Count))
                    {
                        continue;
                    }

                    if (array.Count > 4096)
                    {
                        throw new InvalidOperationException("Expression array length limit exceeded.");
                    }

                    bool matches = true;
                    foreach (object? item in array)
                    {
                        if (--context.Remaining < 0)
                        {
                            throw new InvalidOperationException("Expression evaluation budget exceeded.");
                        }

                        if (itemType is not null && !(itemType == "string" && item is string) &&
                            !(itemType == "boolean" && item is bool) && !(itemType == "number" && IsNumber(item)))
                        {
                            matches = false;
                            break;
                        }
                    }

                    if (matches)
                    {
                        return array;
                    }
                }

                throw new InvalidOperationException("No array type assertion succeeded.");
            };
        }

        int n = value.GetArrayLength() - 1;
        var args = new Func<Evaluation, object?>[n];
        bool interpolates = op is "interpolate" or "interpolate-lab" or "interpolate-hcl" or "interpolate-oklab" or "interpolate-oklch";
        CubicBezierTiming? timing = null;
        if (interpolates)
        {
            Require(n >= 4 && n % 2 == 0, op);
            JsonElement mode = value[1];
            Require(mode.ValueKind == JsonValueKind.Array && mode.GetArrayLength() >= 1, op);
            Require(mode[0].ValueKind == JsonValueKind.String, op);
            string? curve = mode[0].GetString();
            Require(
                (curve == "linear" && mode.GetArrayLength() == 1) ||
                (curve == "exponential" && mode.GetArrayLength() == 2) ||
                (curve == "cubic-bezier" && mode.GetArrayLength() == 5),
                op);
            double basis = 1;
            if (curve == "exponential")
            {
                Require(mode[1].ValueKind == JsonValueKind.Number, op);
                basis = mode[1].GetDouble();
                Require(double.IsFinite(basis) && basis >= 0, op);
            }
            else if (curve == "cubic-bezier")
            {
                for (int control = 1; control <= 4; control++)
                {
                    Require(
                        mode[control].ValueKind == JsonValueKind.Number &&
                        mode[control].TryGetDouble(out double coordinate) && double.IsFinite(coordinate) && coordinate is >= 0 and <= 1,
                        op);
                }

                timing = new(mode[1].GetDouble(), mode[2].GetDouble(), mode[3].GetDouble(), mode[4].GetDouble());
            }

            args[0] = _ => basis;
        }

        for (int i = interpolates ? 1 : 0; i < n; i++)
        {
            if (op == "match" && i % 2 == 1 && i < n - 1)
            {
                object? labels = Literal(value[i + 1]);
                args[i] = _ => labels;
            }
            else
            {
                args[i] = Compile(value[i + 1], ref nodes, variables);
            }
        }

        bool valid = op switch
        {
            "line-progress" or "zoom" or "id" or "geometry-type" or "properties" or "e" or "pi" or "ln2" => n == 0,
            "image" or "!" or "to-boolean" or "to-rgba" or "to-string" or "typeof" or "length" or "upcase" or "downcase" or "abs" or "ceil" or "floor" or "round" or "sqrt" or "ln" or "log2" or "sin" or "cos" or "tan" or "asin" or "acos" or "atan" or "log10" => n == 1,
            "==" or "!=" or ">" or ">=" or "<" or "<=" or "/" or "%" or "^" or "at" or "at-interpolated" or "in" or "!in" or "split" or "join" => n == 2,
            "get" or "has" or "-" => n is 1 or 2,
            "slice" or "index-of" => n is 2 or 3,
            "+" or "*" or "min" or "max" or "all" or "any" or "concat" or "coalesce" or "to-number" or "number" or "string" or "boolean" or "object" => n >= 1,
            "case" => n >= 3 && n % 2 == 1,
            "match" => n >= 4 && n % 2 == 0,
            "step" => n >= 2 && n % 2 == 0,
            "interpolate" or "interpolate-lab" or "interpolate-hcl" or "interpolate-oklab" or "interpolate-oklch" => true,
            "rgb" => n == 3,
            "rgba" => n == 4,
            "to-color" => n >= 1,
            _ => false,
        };
        Require(valid, op);
        if (op == "step" || interpolates)
        {
            double previous = double.NegativeInfinity;
            for (int i = 3; i < value.GetArrayLength(); i += 2)
            {
                Require(value[i].ValueKind == JsonValueKind.Number, op);
                double stop = value[i].GetDouble();
                Require(double.IsFinite(stop) && stop > previous, op);
                previous = stop;
            }
        }

        return context =>
        {
            object? A(int index) => args[index](context);
            double D(int index) => Numeric(A(index));
            bool B(int index) => A(index) is bool result ? result : throw new InvalidOperationException("Expected boolean expression value.");
            switch (op)
            {
                case "e": return Math.E;
                case "pi": return Math.PI;
                case "ln2": return Math.Log(2);
                case "zoom": return context.Zoom;
                case "line-progress": return context.LineProgress ?? throw new InvalidOperationException("line-progress requires an explicit line-gradient context.");
                case "id": return context.Feature.Id;
                case "properties": return FeatureProperties(context);
                case "geometry-type": return context.Feature.GeometryType.ToString() switch { "LineString" => "LineString", "Point" => "Point", _ => "Polygon" };
                case "get":
                case "has":
                    string key = A(0) as string ?? throw new InvalidOperationException("Property name must be a string.");
                    if (n == 2)
                    {
                        if (A(1) is not IReadOnlyDictionary<string, object?> source)
                        {
                            throw new InvalidOperationException("Property source must be an object.");
                        }

                        bool found = source.TryGetValue(key, out object? property);
                        return op == "has" ? found : property;
                    }

                    foreach (MapTileAttribute attribute in context.Feature.Attributes)
                    {
                        if (attribute.Name == key)
                        {
                            return op == "has" ? true : attribute.Value;
                        }
                    }

                    return op == "has" ? false : null;
                case "image":
                    if (--context.RemainingImages < 0)
                    {
                        throw new InvalidOperationException("Image selector evaluation capacity exceeded.");
                    }

                    string imageName = A(0) as string ?? throw new InvalidOperationException("Image names must be strings.");
                    return imageName.Length == 0 ? null : new MapStyleResolvedImage(imageName, context.AvailableImages?.Contains(imageName) == true);
                case "coalesce":
                    string? requestedImage = null;
                    for (int i = 0; i < n; i++)
                    {
                        object? item = A(i);
                        if (item is MapStyleResolvedImage { Available: false } missing)
                        {
                            requestedImage ??= missing.Name;
                            if (i == n - 1)
                            {
                                return requestedImage;
                            }

                            continue;
                        }

                        if (item is not null)
                        {
                            return item;
                        }
                    }

                    return null;
                case "case":
                    for (int i = 0; i < n - 1; i += 2)
                    {
                        if (B(i))
                        {
                            return A(i + 1);
                        }
                    }

                    return A(n - 1);
                case "match":
                    object? input = A(0);
                    for (int i = 1; i < n - 1; i += 2)
                    {
                        object? labels = A(i);
                        if (labels is IReadOnlyList<object?> list ? list.Any(label => Equal(input, label)) : Equal(input, labels))
                        {
                            return A(i + 1);
                        }
                    }

                    return A(n - 1);
                case "step":
                    double stepInput = D(0);
                    object? output = A(1);
                    for (int i = 2; i < n && stepInput >= D(i); i += 2)
                    {
                        output = A(i + 1);
                    }

                    return output;
                case "interpolate":
                case "interpolate-lab":
                case "interpolate-hcl":
                case "interpolate-oklab":
                case "interpolate-oklch":
                    object? Stop(int index) => op == "interpolate" ? A(index) : MapStylePerceptualColor.Color(A(index));
                    if (n == 4)
                    {
                        return Stop(3);
                    }

                    double x = D(1);
                    if (x <= D(2))
                    {
                        return Stop(3);
                    }

                    for (int i = 4; i < n; i += 2)
                    {
                        double upper = D(i);
                        if (x < upper)
                        {
                            double lower = D(i - 2);
                            double basis = D(0);
                            double t = basis == 1 ? (x - lower) / (upper - lower) : (Math.Pow(basis, x - lower) - 1) / (Math.Pow(basis, upper - lower) - 1);
                            t = Finite(timing is null ? t : timing.Transform(t));
                            return op == "interpolate" ? Interpolate(A(i - 1), A(i + 1), t)
                                : MapStylePerceptualColor.Interpolate(MapStylePerceptualColor.Color(A(i - 1)), MapStylePerceptualColor.Color(A(i + 1)), t, op);
                        }
                    }

                    return Stop(n - 1);
                case "all": return Enumerable.Range(0, n).All(B);
                case "any": return Enumerable.Range(0, n).Any(B);
                case "!": return !B(0);
                case "==": return Equal(A(0), A(1));
                case "!=": return !Equal(A(0), A(1));
                case ">": return Compare(A(0), A(1)) > 0;
                case ">=": return Compare(A(0), A(1)) >= 0;
                case "<": return Compare(A(0), A(1)) < 0;
                case "<=": return Compare(A(0), A(1)) <= 0;
                case "+": return Finite(Enumerable.Range(0, n).Sum(D));
                case "*": return Finite(Enumerable.Range(0, n).Aggregate(1d, (a, i) => a * D(i)));
                case "-": return Finite(n == 1 ? -D(0) : D(0) - D(1));
                case "/": return Finite(D(0) / D(1));
                case "%": return Finite(D(0) % D(1));
                case "^": return Finite(Math.Pow(D(0), D(1)));
                case "min": return Enumerable.Range(0, n).Min(D);
                case "max": return Enumerable.Range(0, n).Max(D);
                case "abs": return Math.Abs(D(0));
                case "ceil": return Math.Ceiling(D(0));
                case "floor": return Math.Floor(D(0));
                case "round": return Math.Round(D(0), MidpointRounding.AwayFromZero);
                case "sqrt": return Finite(Math.Sqrt(D(0)));
                case "ln": return Finite(Math.Log(D(0)));
                case "log2": return Finite(Math.Log2(D(0)));
                case "log10": return Finite(Math.Log10(D(0)));
                case "asin": return Finite(Math.Asin(D(0)));
                case "acos": return Finite(Math.Acos(D(0)));
                case "atan": return Math.Atan(D(0));
                case "sin": return Math.Sin(D(0));
                case "cos": return Math.Cos(D(0));
                case "tan": return Finite(Math.Tan(D(0)));
                case "to-boolean":
                    object? truth = A(0);
                    return truth switch
                    {
                        null => false,
                        bool boolean => boolean,
                        string text => text.Length != 0,
                        _ when MapStyleNumber.IsNumber(truth) => Convert.ToDouble(truth, CultureInfo.InvariantCulture) is double number && number != 0 && !double.IsNaN(number),
                        _ => true,
                    };
                case "to-rgba":
                    object? colorValue = A(0);
                    if (colorValue is string colorText && MapStyleColor.TryParse(colorText, out SRgba<float> parsedChannels))
                    {
                        colorValue = parsedChannels;
                    }

                    if (colorValue is not SRgba<float> channels)
                    {
                        throw new InvalidOperationException("Expected a color expression value.");
                    }

                    return Array.AsReadOnly<object?>([(double)channels.R * 255, (double)channels.G * 255, (double)channels.B * 255, (double)channels.A]);
                case "to-string": return StringValue(A(0));
                case "upcase": return ((string)A(0)!).ToUpperInvariant();
                case "downcase": return ((string)A(0)!).ToLowerInvariant();
                case "concat": return Bounded(string.Concat(Enumerable.Range(0, n).Select(i => Convert.ToString(A(i), CultureInfo.InvariantCulture))));
                case "typeof": return TypeName(A(0), context);
                case "length": return A(0) switch { string lengthText => (double)CodePointCount(lengthText), IReadOnlyList<object?> array => (double)array.Count, _ => throw new InvalidOperationException("Expected string or array.") };
                case "split": return SplitText(A(0), A(1), context);
                case "join": return JoinText(A(0), A(1), context);
                case "slice": return Slice(A(0), D(1), n == 3 ? D(2) : null);
                case "at-interpolated":
                    double fractionalIndex = D(0);
                    if (A(1) is not IReadOnlyList<object?> samples || fractionalIndex < 0 || fractionalIndex > samples.Count - 1)
                    {
                        throw new InvalidOperationException("Interpolated array index must be in range.");
                    }

                    int lowerIndex = (int)Math.Floor(fractionalIndex);
                    double lowerSample = Numeric(samples[lowerIndex]);
                    if (fractionalIndex == lowerIndex)
                    {
                        return lowerSample;
                    }

                    double upperSample = Numeric(samples[lowerIndex + 1]);
                    double fraction = fractionalIndex - lowerIndex;
                    return Finite((lowerSample * (1 - fraction)) + (upperSample * fraction));
                case "index-of": return IndexOf(A(0), A(1), n == 3 ? D(2) : 0);
                case "at":
                    double index = D(0);
                    if (A(1) is not IReadOnlyList<object?> values || index < 0 || index >= values.Count || index != Math.Truncate(index))
                    {
                        throw new InvalidOperationException("Array index must be an in-range integer.");
                    }

                    return values[(int)index];
                case "in":
                case "!in":
                    object? needle = A(0);
                    object? haystack = A(1);
                    if (needle is not (null or string or bool) && !IsNumber(needle))
                    {
                        throw new InvalidOperationException("Membership needle must be a scalar.");
                    }

                    bool contains = haystack switch
                    {
                        null or false => false,
                        string textHaystack => textHaystack.Contains(needle is null ? "null" : StringValue(needle), StringComparison.Ordinal),
                        IReadOnlyList<object?> arrayHaystack => arrayHaystack.Any(item => Equal(needle, item)),
                        _ => throw new InvalidOperationException("Membership requires a string pair or array haystack."),
                    };
                    return op == "in" ? contains : !contains;
                case "rgb":
                case "rgba": return MapStyleColor.Rgba(D(0), D(1), D(2), n == 4 ? D(3) : 1);
                case "to-color":
                    for (int i = 0; i < n; i++)
                    {
                        object? color = A(i);
                        if (color is SRgba<float> rgba)
                        {
                            return rgba;
                        }

                        if (color is string name && MapStyleColor.TryParse(name, out SRgba<float> parsed))
                        {
                            return parsed;
                        }
                    }

                    throw new InvalidOperationException("No color conversion succeeded.");
                case "object":
                case "number":
                case "string":
                case "boolean":
                case "to-number":
                    for (int i = 0; i < n; i++)
                    {
                        object? item = A(i);
                        if ((op == "object" && item is IReadOnlyDictionary<string, object?>) || (op == "string" && item is string) || (op == "boolean" && item is bool) || (op == "number" && IsNumber(item)))
                        {
                            return item;
                        }

                        if (op == "to-number")
                        {
                            if (item is null)
                            {
                                return 0d;
                            }

                            if (item is bool flag)
                            {
                                return flag ? 1d : 0d;
                            }

                            if (TryNumber(item, out double number))
                            {
                                return number;
                            }
                        }
                    }

                    throw new InvalidOperationException("No expression type assertion or conversion succeeded.");
                default: throw new NotSupportedException(op);
            }
        };
    }

    private static string TypeName(object? value, Evaluation context)
    {
        if (--context.Remaining < 0)
        {
            throw new InvalidOperationException("Expression evaluation budget exceeded.");
        }

        if (value is IReadOnlyList<object?> array)
        {
            string? itemType = null;
            foreach (object? item in array)
            {
                string next = TypeName(item, context);
                itemType = itemType is null ? next : itemType == next ? itemType : "value";
            }

            return $"array<{itemType ?? "value"}, {array.Count}>";
        }

        return value switch
        {
            null => "null",
            string => "string",
            bool => "boolean",
            SRgba<float> => "color",
            MapStyleResolvedImage => "resolvedImage",
            IReadOnlyDictionary<string, object?> => "object",
            _ => "number",
        };
    }

    private static string StringValue(object? value) => value switch
    {
        null => string.Empty,
        string text => text,
        MapStyleResolvedImage image => image.Name,
        bool flag => flag ? "true" : "false",
        IReadOnlyList<object?> array => JsonArrayString(array),
        IReadOnlyDictionary<string, object?> dictionary => JsonArrayString(dictionary),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty,
    };

    private static string JsonArrayString(object array)
    {
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            WriteJsonValue(writer, array, 0);
        }

        string json = System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan);
        System.Text.StringBuilder? result = null;
        int copied = 0;
        for (int index = 0; index + 1 < json.Length; index++)
        {
            if (json[index] != '\\')
            {
                continue;
            }

            if (json[index + 1] == '\\')
            {
                index++;
                continue;
            }

            if (index + 11 < json.Length && json[index + 1] == 'u' && json[index + 6] == '\\' && json[index + 7] == 'u'
                && ushort.TryParse(json.AsSpan(index + 2, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort high)
                && ushort.TryParse(json.AsSpan(index + 8, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort low)
                && char.IsHighSurrogate((char)high) && char.IsLowSurrogate((char)low))
            {
                result ??= new System.Text.StringBuilder(json.Length);
                result.Append(json, copied, index - copied).Append((char)high).Append((char)low);
                copied = index + 12;
                index += 11;
            }
        }

        return result is null ? json : result.Append(json, copied, json.Length - copied).ToString();
    }

    private static void WriteJsonValue(Utf8JsonWriter writer, object? value, int depth)
    {
        if (depth > 64 || writer.BytesCommitted + writer.BytesPending > 98304)
        {
            throw new InvalidOperationException("Expression JSON conversion capacity exceeded.");
        }

        switch (value)
        {
            case null: writer.WriteNullValue(); break;
            case string text: writer.WriteStringValue(Bounded(text)); break;
            case bool flag: writer.WriteBooleanValue(flag); break;
            case long number: writer.WriteNumberValue(number); break;
            case ulong number: writer.WriteNumberValue(number); break;
            case decimal number: writer.WriteNumberValue(number); break;
            case IReadOnlyDictionary<string, object?> dictionary:
                writer.WriteStartObject();
                foreach ((string key, object? item) in dictionary)
                {
                    writer.WritePropertyName(Bounded(key));
                    WriteJsonValue(writer, item, depth + 1);
                }

                writer.WriteEndObject();
                break;
            case IReadOnlyList<object?> list:
                writer.WriteStartArray();
                foreach (object? item in list)
                {
                    WriteJsonValue(writer, item, depth + 1);
                }

                writer.WriteEndArray();
                break;
            default:
                if (!MapStyleNumber.TryGet(value, out double numeric) || !double.IsFinite(numeric))
                {
                    throw new InvalidOperationException("Unsupported expression JSON scalar.");
                }

                writer.WriteNumberValue(numeric);
                break;
        }

        if (writer.BytesCommitted + writer.BytesPending > 98304)
        {
            throw new InvalidOperationException("Expression JSON conversion capacity exceeded.");
        }
    }

    private static bool TryNumber(object value, out double number)
    {
        object? scalar = value;
        while (scalar is IReadOnlyList<object?> array)
        {
            if (array.Count > 1)
            {
                number = 0;
                return false;
            }

            scalar = array.Count == 0 ? null : array[0];
        }

        string text = StringValue(scalar).Trim();
        if (text.Length == 0)
        {
            number = 0;
            return true;
        }

        if (text.Length > 2 && text[0] == '0' && char.ToLowerInvariant(text[1]) is 'x' or 'b' or 'o')
        {
            int radix = char.ToLowerInvariant(text[1]) switch { 'x' => 16, 'b' => 2, _ => 8 };
            number = 0;
            foreach (char character in text.AsSpan(2))
            {
                int digit = character is >= '0' and <= '9' ? character - '0'
                    : char.ToLowerInvariant(character) is >= 'a' and <= 'f' ? char.ToLowerInvariant(character) - 'a' + 10 : -1;
                if (digit < 0 || digit >= radix)
                {
                    return false;
                }

                number = (number * radix) + digit;
            }

            return double.IsFinite(number);
        }

        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number) && double.IsFinite(number);
    }

    private static double IndexOf(object? needle, object? haystack, double start)
    {
        if (needle is not (null or string or bool) && !IsNumber(needle))
        {
            throw new InvalidOperationException("Search needle must be a scalar.");
        }

        double integer = Math.Truncate(start);
        if (haystack is string text)
        {
            string search = needle switch
            {
                null => "null",
                bool boolean => boolean ? "true" : "false",
                _ => Convert.ToString(needle, CultureInfo.InvariantCulture)!,
            };
            int first = (int)Math.Clamp(integer, 0, text.Length);
            int rawIndex = text.IndexOf(search, first, StringComparison.Ordinal);
            return rawIndex < 0 ? -1 : CodePointCount(text[..rawIndex]);
        }

        if (haystack is IReadOnlyList<object?> values)
        {
            int first = (int)Math.Clamp(integer < 0 ? values.Count + integer : integer, 0, values.Count);
            for (int i = first; i < values.Count; i++)
            {
                if (Equal(needle, values[i]))
                {
                    return i;
                }
            }

            return -1;
        }

        throw new InvalidOperationException("Search requires a string pair or array haystack.");
    }

    private static object Slice(object? input, double begin, double? end)
    {
        if (input is string text)
        {
            int count = CodePointCount(text);
            int start = SliceIndex(begin, count);
            int finish = Math.Max(start, SliceIndex(end ?? count, count));
            int startOffset = CodePointOffset(text, start);
            int endOffset = CodePointOffset(text, finish);
            return text[startOffset..endOffset];
        }

        if (input is IReadOnlyList<object?> values && values.Count <= 4096)
        {
            int start = SliceIndex(begin, values.Count);
            int finish = Math.Max(start, SliceIndex(end ?? values.Count, values.Count));
            object?[] result = new object?[finish - start];
            for (int i = start; i < finish; i++)
            {
                result[i - start] = values[i];
            }

            return Array.AsReadOnly(result);
        }

        throw new InvalidOperationException("Slice requires a bounded string or array.");
    }

    private static int CodePointCount(string text)
    {
        int count = 0;
        for (int offset = 0; offset < text.Length; count++)
        {
            offset += char.IsSurrogatePair(text, offset) ? 2 : 1;
        }

        return count;
    }

    private static int CodePointOffset(string text, int index)
    {
        int offset = 0;
        for (int i = 0; i < index; i++)
        {
            offset += char.IsSurrogatePair(text, offset) ? 2 : 1;
        }

        return offset;
    }

    private static int SliceIndex(double index, int length)
    {
        double integer = Math.Truncate(index);
        return (int)Math.Clamp(integer < 0 ? length + integer : integer, 0, length);
    }

    private static object? Literal(JsonElement value)
    {
        int remaining = 4096;
        return Copy(value);

        object? Copy(JsonElement item)
        {
            if (--remaining < 0)
            {
                throw new NotSupportedException("Expression literal node limit exceeded.");
            }

            return item.ValueKind switch
            {
                JsonValueKind.Null => null,
                JsonValueKind.String => Bounded(item.GetString()!),
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.Number => Finite(item.GetDouble()),
                JsonValueKind.Array => Array.AsReadOnly(item.EnumerateArray().Select(Copy).ToArray()),
                JsonValueKind.Object => new System.Collections.ObjectModel.ReadOnlyDictionary<string, object?>(
                    item.EnumerateObject().ToDictionary(property => Bounded(property.Name), property => Copy(property.Value), StringComparer.Ordinal)),
                _ => throw new NotSupportedException("Unsupported expression literal."),
            };
        }
    }

    private static string Bounded(string value) => value.Length <= 16384 ? value : throw new InvalidOperationException("Expression string limit exceeded.");

    private static void Require(bool condition, string op)
    {
        if (!condition)
        {
            throw new NotSupportedException($"Unsupported expression syntax: {op}.");
        }
    }

    private static bool IsNumber(object? value) => MapStyleNumber.IsNumber(value);

    private static double Numeric(object? value) => MapStyleNumber.Require(value);

    private static double Finite(double value) => double.IsFinite(value) ? value : throw new InvalidOperationException("Non-finite expression result.");

    private static bool Equal(object? left, object? right) => IsNumber(left) && IsNumber(right) ? Convert.ToDecimal(left, CultureInfo.InvariantCulture) == Convert.ToDecimal(right, CultureInfo.InvariantCulture) : Equals(left, right);

    private static int Compare(object? left, object? right) => left is string a && right is string b ? string.CompareOrdinal(a, b) : Numeric(left).CompareTo(Numeric(right));

    private static object Interpolate(object? a, object? b, double t)
    {
        if (a is string textA && b is string textB && MapStyleColor.TryParse(textA, out SRgba<float> parsedA) && MapStyleColor.TryParse(textB, out SRgba<float> parsedB))
        {
            a = parsedA;
            b = parsedB;
        }

        if (a is SRgba<float> ca && b is SRgba<float> cb)
        {
            float f = (float)t;
            return new SRgba<float>(ca.R + ((cb.R - ca.R) * f), ca.G + ((cb.G - ca.G) * f), ca.B + ((cb.B - ca.B) * f), ca.A + ((cb.A - ca.A) * f));
        }

        if (a is IReadOnlyList<object?> aa && b is IReadOnlyList<object?> bb && aa.Count == bb.Count)
        {
            return Array.AsReadOnly(Enumerable.Range(0, aa.Count).Select(i => (object?)(Numeric(aa[i]) + ((Numeric(bb[i]) - Numeric(aa[i])) * t))).ToArray());
        }

        return Finite(Numeric(a) + ((Numeric(b) - Numeric(a)) * t));
    }

    private sealed class LineProgressBudget
    {
        public int StringCharacters { get; set; } = 262144;
    }

    private sealed class Evaluation(MapTileFeature feature, double zoom, double? lineProgress = null, LineProgressBudget? progressBudget = null, IReadOnlySet<string>? availableImages = null)
    {
        public MapTileFeature Feature { get; } = feature;

        public double Zoom { get; } = zoom;

        public double? LineProgress { get; } = lineProgress;

        public LineProgressBudget? ProgressBudget { get; } = progressBudget;

        public IReadOnlySet<string>? AvailableImages { get; } = availableImages;

        public IReadOnlyDictionary<string, object?>? Properties { get; set; }

        public int RemainingNumberFormats { get; set; } = 64;

        public int RemainingImages { get; set; } = 64;

        public long RemainingCollectionBytes { get; set; } = 262144;

        public int Remaining { get; set; } = 8192;
    }
}
