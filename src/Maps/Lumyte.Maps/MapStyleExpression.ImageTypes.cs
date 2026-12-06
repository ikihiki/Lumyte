using System.Text.Json;
using System.Text.Json.Nodes;

namespace Lumyte.Maps;

/// <summary>Bounded image-selector type propagation and conditional resolved-image coercion outside Record.</summary>
public sealed partial class MapStyleExpression
{
    private enum ImageValueType
    {
        Unknown,
        Null,
        String,
        Number,
        Boolean,
        Color,
        Array,
        Object,
        Image,
    }

    private static MapStyleExpression ParseTypedImageSelector(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (json.Length > 65536)
        {
            throw new ArgumentException("Expression character limit exceeded.", nameof(json));
        }

        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 32 });
        if (!ContainsOperator(document.RootElement, "image"))
        {
            return ParseCore(json, false, true);
        }

        var node = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { MaxDepth = 32 });
        int nodes = 0;
        _ = ImageType(node, new(StringComparer.Ordinal), ref nodes);
        string normalized = node?.ToJsonString() ?? "null";
        if (normalized.Length > 65536)
        {
            throw new NotSupportedException("Normalized image selector exceeds expression capacity.");
        }

        return ParseCore(normalized, false, true);
    }

    private static ImageValueType ImageType(JsonNode? node, Dictionary<string, ImageValueType> variables, ref int nodes)
    {
        Require(++nodes <= 1024, "image selector type nodes");
        if (node is not JsonArray array)
        {
            return node?.GetValueKind() switch
            {
                null or JsonValueKind.Null => ImageValueType.Null,
                JsonValueKind.String => ImageValueType.String,
                JsonValueKind.Number => ImageValueType.Number,
                JsonValueKind.True or JsonValueKind.False => ImageValueType.Boolean,
                _ => ImageValueType.Object,
            };
        }

        Require(array.Count > 0 && array[0] is JsonValue, "image selector operator");
        string op = array[0]!.GetValue<string>();
        if (op == "literal")
        {
            Require(array.Count == 2, op);
            return array[1] is JsonArray ? ImageValueType.Array : ImageType(array[1], variables, ref nodes);
        }

        if (op == "number-format")
        {
            Require(array.Count == 3 && array[2] is JsonObject, "number-format options");
            Require(ImageType(array[1], variables, ref nodes) is ImageValueType.Unknown or ImageValueType.Number, "number-format number");
            foreach (KeyValuePair<string, JsonNode?> option in (JsonObject)array[2]!)
            {
                if (option.Value is null || option.Value.GetValueKind() is JsonValueKind.Null or JsonValueKind.False ||
                    (option.Value.GetValueKind() == JsonValueKind.Number && option.Value.GetValue<double>() == 0) ||
                    (option.Value.GetValueKind() == JsonValueKind.String && option.Value.GetValue<string>() == string.Empty))
                {
                    continue;
                }

                ImageValueType type = ImageType(option.Value, variables, ref nodes);
                Require(type == ImageValueType.Unknown || type == (option.Key is "locale" or "currency" or "unit" ? ImageValueType.String : ImageValueType.Number), "number-format option type");
            }

            return ImageValueType.String;
        }

        if (op == "var")
        {
            Require(array.Count == 2 && array[1]?.GetValueKind() == JsonValueKind.String, op);
            return variables.TryGetValue(array[1]!.GetValue<string>(), out ImageValueType variable) ? variable : ImageValueType.Unknown;
        }

        if (op == "let")
        {
            Require(array.Count >= 4 && array.Count % 2 == 0, op);
            var scope = new Dictionary<string, ImageValueType>(variables, StringComparer.Ordinal);
            for (int index = 1; index < array.Count - 1; index += 2)
            {
                Require(array[index]?.GetValueKind() == JsonValueKind.String, op);
                scope[array[index]!.GetValue<string>()] = ImageType(array[index + 1], scope, ref nodes);
            }

            return ImageType(array[^1], scope, ref nodes);
        }

        var types = new ImageValueType[array.Count];
        for (int index = 1; index < array.Count; index++)
        {
            if ((op == "match" && index % 2 == 0 && index < array.Count - 1) || (op.StartsWith("interpolate", StringComparison.Ordinal) && index == 1))
            {
                continue;
            }

            types[index] = ImageType(array[index], variables, ref nodes);
        }

        if (op is "split" or "join")
        {
            Require(array.Count == 3 && types[2] is ImageValueType.Unknown or ImageValueType.String, "text array separator");
            Require(types[1] == ImageValueType.Unknown || types[1] == (op == "split" ? ImageValueType.String : ImageValueType.Array), "text array input");
            return op == "split" ? ImageValueType.Array : ImageValueType.String;
        }

        if (op == "image")
        {
            Require(array.Count == 2 && types[1] is ImageValueType.Unknown or ImageValueType.String, "image string input");
            return ImageValueType.Image;
        }

        if (op is "coalesce" or "case" or "match" or "step")
        {
            int first = op == "coalesce" ? 1 : op == "match" ? 3 : 2;
            Require(array.Count > first, op);
            if (op == "case")
            {
                Require(array.Count >= 4 && array.Count % 2 == 0, op);
                for (int index = 1; index < array.Count - 1; index += 2)
                {
                    Require(types[index] is ImageValueType.Unknown or ImageValueType.Boolean, "case boolean condition");
                }
            }

            if (op == "step")
            {
                Require(types[1] is ImageValueType.Unknown or ImageValueType.Number, "step numeric input");
            }

            ImageValueType expected = types[first];
            for (int index = first + (op == "coalesce" ? 1 : 2); index < array.Count; index += op == "coalesce" ? 1 : 2)
            {
                ImageBranch(array, types, index, expected, op != "coalesce");
            }

            if (op is "case" or "match")
            {
                ImageBranch(array, types, array.Count - 1, expected, true);
            }

            return expected;
        }

        if (op.StartsWith("interpolate", StringComparison.Ordinal))
        {
            for (int index = 4; index < types.Length; index += 2)
            {
                Require(types[index] != ImageValueType.Image, "image interpolation");
            }

            return ImageValueType.Unknown;
        }

        return op switch
        {
            "to-string" or "typeof" or "concat" or "upcase" or "downcase" or "string" or "geometry-type" => ImageValueType.String,
            "zoom" or "line-progress" or "e" or "pi" or "ln2" or "to-number" or "number" or "+" or "-" or "*" or "/" or "%" or "^" or "min" or "max" or "abs" or "ceil" or "floor" or "round" or "sqrt" or "ln" or "log2" or "log10" or "sin" or "cos" or "tan" or "asin" or "acos" or "atan" or "length" or "index-of" => ImageValueType.Number,
            "has" or "==" or "!=" or "<" or ">" or "<=" or ">=" or "all" or "any" or "!" or "in" or "!in" or "boolean" or "to-boolean" => ImageValueType.Boolean,
            "rgb" or "rgba" or "to-color" => ImageValueType.Color,
            "array" or "to-rgba" => ImageValueType.Array,
            "object" or "properties" => ImageValueType.Object,
            _ => ImageValueType.Unknown,
        };
    }

    private static void ImageBranch(JsonArray array, ImageValueType[] types, int index, ImageValueType expected, bool coerce)
    {
        ImageValueType actual = types[index];
        Require(expected == ImageValueType.Unknown || actual == ImageValueType.Unknown || expected == actual || (expected == ImageValueType.Image && actual == ImageValueType.String), "image selector branch type");
        if (coerce && expected == ImageValueType.Image && actual is ImageValueType.Unknown or ImageValueType.String)
        {
            JsonNode? value = array[index];
            array[index] = null;
            array[index] = new JsonArray("image", value);
        }
    }
}
