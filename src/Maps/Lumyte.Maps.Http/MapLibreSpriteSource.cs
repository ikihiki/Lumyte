using System.Text.Json;

namespace Lumyte.Maps.Http;

/// <summary>Copied scoped style sprite declarations with deterministic1x/2x resource URLs.</summary>
public sealed class MapLibreSpriteSource
{
    private MapLibreSpriteSource(string id, Uri jsonUri, Uri pngUri, int pixelRatio)
    {
        Id = id;
        JsonUri = jsonUri;
        PngUri = pngUri;
        PixelRatio = pixelRatio;
    }

    /// <summary>Gets the sprite namespace; default uses unprefixed image names.</summary>
    public string Id { get; }

    /// <summary>Gets the fully scoped metadata URI.</summary>
    public Uri JsonUri { get; }

    /// <summary>Gets the fully scoped atlas image URI.</summary>
    public Uri PngUri { get; }

    /// <summary>Gets the selected asset density,1 or2; no implicit network fallback occurs.</summary>
    public int PixelRatio { get; }

    /// <summary>Prepares legacy sprite strings or up to16 named sprite declarations from an acquired style.</summary>
    /// <param name="json">Version8 style document, at most4Mi characters/depth32.</param>
    /// <param name="styleUri">Scoped style base URI.</param>
    /// <param name="policy">Immutable allowed origin/directory policy.</param>
    /// <param name="pixelRatio">Selects1x or2x assets; other values reject.</param>
    /// <param name="cancellationToken">Preparation stop signal.</param>
    /// <returns>Copied read-only declarations, empty when sprite is absent.</returns>
    public static IReadOnlyList<MapLibreSpriteSource> Parse(string json, Uri styleUri, HttpMvtPolicy policy, int pixelRatio = 1, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentNullException.ThrowIfNull(styleUri);
        ArgumentNullException.ThrowIfNull(policy);
        cancellationToken.ThrowIfCancellationRequested();
        policy.Validate(styleUri);
        if (json.Length > 4 * 1024 * 1024 || styleUri.AbsoluteUri.Length > 2048 || pixelRatio is not (1 or 2))
        {
            throw new ArgumentException("Sprite source document/density capacity exceeded.");
        }

        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 32 });
        JsonElement root = document.RootElement;
        if (root.GetProperty("version").GetInt32() != 8)
        {
            throw new NotSupportedException("Only style version8 sprite declarations are supported.");
        }

        int definitions = 0;
        foreach (JsonProperty property in root.EnumerateObject())
        {
            if (property.NameEquals("sprite") && ++definitions > 1)
            {
                throw new ArgumentException("Duplicate style sprite property.");
            }
        }

        if (!root.TryGetProperty("sprite", out JsonElement sprites))
        {
            return Array.Empty<MapLibreSpriteSource>();
        }

        var output = new List<MapLibreSpriteSource>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        if (sprites.ValueKind == JsonValueKind.String)
        {
            output.Add(Create("default", sprites.GetString()!, styleUri, policy, pixelRatio));
        }
        else
        {
            if (sprites.ValueKind != JsonValueKind.Array || sprites.GetArrayLength() > 16)
            {
                throw new ArgumentException("Sprite declarations require a string or at most16 named sources.");
            }

            foreach (JsonElement sprite in sprites.EnumerateArray())
            {
                cancellationToken.ThrowIfCancellationRequested();
                var keys = new HashSet<string>(StringComparer.Ordinal);
                foreach (JsonProperty property in sprite.EnumerateObject())
                {
                    if (!keys.Add(property.Name) || property.Name is not ("id" or "url"))
                    {
                        throw new NotSupportedException("Duplicate or unsupported named sprite property.");
                    }
                }

                string id = sprite.GetProperty("id").GetString() ?? string.Empty;
                if (!ids.Add(id))
                {
                    throw new ArgumentException("Duplicate sprite namespace.");
                }

                output.Add(Create(id, sprite.GetProperty("url").GetString() ?? string.Empty, styleUri, policy, pixelRatio));
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        return Array.AsReadOnly(output.ToArray());
    }

    /// <summary>Creates the exact image lookup name without changing source image names.</summary>
    /// <param name="name">Image identity inside this sprite atlas, at most256 characters.</param>
    /// <returns>Unprefixed default name or namespace:name.</returns>
    public string QualifyImageName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (name.Length > 256)
        {
            throw new ArgumentException("Sprite image identity capacity exceeded.");
        }

        return Id == "default" ? name : Id + ":" + name;
    }

    private static MapLibreSpriteSource Create(string id, string address, Uri styleUri, HttpMvtPolicy policy, int pixelRatio)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(address);
        if (id.Length > 256 || address.Length > 2048)
        {
            throw new ArgumentException("Sprite namespace or URL capacity exceeded.");
        }

        var baseUri = new Uri(styleUri, address);
        policy.Validate(baseUri);
        string suffix = pixelRatio == 2 ? "@2x" : string.Empty;
        var jsonUri = new Uri(baseUri.AbsoluteUri + suffix + ".json");
        var pngUri = new Uri(baseUri.AbsoluteUri + suffix + ".png");
        if (jsonUri.AbsoluteUri.Length > 2048 || pngUri.AbsoluteUri.Length > 2048)
        {
            throw new ArgumentException("Expanded sprite URI capacity exceeded.");
        }

        policy.Validate(jsonUri);
        policy.Validate(pngUri);
        return new(id, jsonUri, pngUri, pixelRatio);
    }
}
