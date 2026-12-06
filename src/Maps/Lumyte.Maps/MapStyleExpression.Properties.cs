using System.Collections.ObjectModel;

namespace Lumyte.Maps;

/// <summary>Evaluation-local immutable scalar feature properties, admitted before dictionary allocation.</summary>
public sealed partial class MapStyleExpression
{
    private static IReadOnlyDictionary<string, object?> FeatureProperties(Evaluation context)
    {
        if (context.Properties is { } cached)
        {
            return cached;
        }

        if (context.Feature.Attributes.Length > 4096 || (context.Remaining -= context.Feature.Attributes.Length) < 0)
        {
            throw new InvalidOperationException("Feature properties exceed attribute or evaluation capacity.");
        }

        long bytes = 256;
        int characters = 0;
        foreach (MapTileAttribute attribute in context.Feature.Attributes)
        {
            if (attribute.Name is null || attribute.Name.Length > 1024)
            {
                throw new InvalidOperationException("Feature property names must contain at most1024 UTF-16 units.");
            }

            characters = checked(characters + attribute.Name.Length);
            if (attribute.Value is string text)
            {
                characters = checked(characters + Bounded(text).Length);
            }
            else if (attribute.Value is not null && attribute.Value is not bool && !MapStyleNumber.TryGet(attribute.Value, out _))
            {
                throw new InvalidOperationException("Feature properties support only null, string, bool or finite numeric scalars.");
            }

            bytes += 48 + (2L * attribute.Name.Length) + (attribute.Value is string value ? 2L * value.Length : 0);
            if (bytes > context.RemainingCollectionBytes)
            {
                throw new InvalidOperationException("Feature properties exceed cumulative collection scratch capacity.");
            }
        }

        if (bytes > context.RemainingCollectionBytes)
        {
            throw new InvalidOperationException("Feature properties exceed fixed collection scratch capacity.");
        }

        if (context.ProgressBudget is { } budget && (budget.StringCharacters -= characters) < 0)
        {
            throw new InvalidOperationException("Feature properties exceed cumulative string capacity.");
        }

        context.RemainingCollectionBytes -= bytes;
        var properties = new Dictionary<string, object?>(context.Feature.Attributes.Length, StringComparer.Ordinal);
        foreach (MapTileAttribute attribute in context.Feature.Attributes)
        {
            // Match the existing direct get/has contract for malformed duplicate-name host inputs.
            properties.TryAdd(attribute.Name, attribute.Value);
        }

        context.Properties = new ReadOnlyDictionary<string, object?>(properties);
        return context.Properties;
    }
}
