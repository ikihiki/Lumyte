using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Maps;

/// <summary>Copied bounded sprite atlas metadata, without image decoding, GPU resources or network ownership.</summary>
public sealed class MapLibreSpriteManifest
{
    private MapLibreSpriteManifest(int width, int height, Dictionary<string, MapLibreSpriteEntry> entries, long metadataBytes, string fingerprint)
    {
        Fingerprint = fingerprint;
        Width = width;
        Height = height;
        Entries = new ReadOnlyDictionary<string, MapLibreSpriteEntry>(entries);
        EstimatedMetadataBytes = metadataBytes;
    }

    /// <summary>Gets the source document or deterministic derived selection SHA256 identity.</summary>
    public string Fingerprint { get; }

    /// <summary>Gets validated atlas texel width.</summary>
    public int Width { get; }

    /// <summary>Gets validated atlas texel height.</summary>
    public int Height { get; }

    /// <summary>Gets the required uncompressed RGBA8 atlas byte capacity.</summary>
    public long RequiredRgbaBytes => (long)Width * Height * 4;

    /// <summary>Gets conservative retained descriptor storage, excluding atlas pixels.</summary>
    public long EstimatedMetadataBytes { get; }

    /// <summary>Gets ordinal immutable sprite descriptors independent of JSON lifetime.</summary>
    public IReadOnlyDictionary<string, MapLibreSpriteEntry> Entries { get; }

    /// <summary>Parses atlas metadata against already known image dimensions outside recording.</summary>
    /// <param name="json">At most4Mi characters, depth16 and4096 descriptors.</param>
    /// <param name="width">Atlas width from an independently validated image header, at most16384.</param>
    /// <param name="height">Atlas height, at most16384.</param>
    /// <param name="maxMetadataBytes">Conservative retained descriptor capacity.</param>
    /// <param name="maxImageBytes">Required RGBA8 capacity limit; no pixels are allocated here.</param>
    /// <param name="cancellationToken">Preparation stop signal.</param>
    /// <returns>Immutable metadata; SDF interpretation and raster preparation remain separate.</returns>
    public static MapLibreSpriteManifest Parse(string json, int width, int height, long maxMetadataBytes = 8 * 1024 * 1024, long maxImageBytes = 64 * 1024 * 1024, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(json);
        cancellationToken.ThrowIfCancellationRequested();
        if (json.Length > 4 * 1024 * 1024 || width is <= 0 or > 16384 || height is <= 0 or > 16384 || (long)width * height * 4 > maxImageBytes || maxMetadataBytes < 512)
        {
            throw new ArgumentException("Sprite atlas preparation capacity exceeded.");
        }

        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException("Sprite metadata must be an object.");
        }

        long charge = 512;
        var entries = new Dictionary<string, MapLibreSpriteEntry>(StringComparer.Ordinal);
        foreach (JsonProperty property in document.RootElement.EnumerateObject())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (entries.Count >= 4096 || string.IsNullOrWhiteSpace(property.Name) || property.Name.Length > 256)
            {
                throw new ArgumentException("Sprite descriptor identity capacity exceeded.");
            }

            JsonElement value = property.Value;
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonProperty field in value.EnumerateObject())
            {
                if (!keys.Add(field.Name) || field.Name is not ("x" or "y" or "width" or "height" or "pixelRatio" or "sdf" or "content" or "stretchX" or "stretchY"))
                {
                    throw new NotSupportedException("Duplicate or unsupported sprite metadata property.");
                }
            }

            int x = value.GetProperty("x").GetInt32();
            int y = value.GetProperty("y").GetInt32();
            int w = value.GetProperty("width").GetInt32();
            int h = value.GetProperty("height").GetInt32();
            double ratio = value.TryGetProperty("pixelRatio", out JsonElement pixelRatio) ? pixelRatio.GetDouble() : 1;
            if (x < 0 || y < 0 || w <= 0 || h <= 0 || (long)x + w > width || (long)y + h > height || !double.IsFinite(ratio) || ratio <= 0 || ratio > 8 || !float.IsFinite(w / (float)ratio) || !float.IsFinite(h / (float)ratio))
            {
                throw new ArgumentException("Invalid sprite region or pixel ratio.");
            }

            bool sdf = value.TryGetProperty("sdf", out JsonElement distanceField) && distanceField.GetBoolean();
            Rect2D content = new(0, 0, w, h);
            if (value.TryGetProperty("content", out JsonElement box))
            {
                if (box.ValueKind != JsonValueKind.Array || box.GetArrayLength() != 4)
                {
                    throw new ArgumentException("Sprite content requires four coordinates.");
                }

                int left = box[0].GetInt32();
                int top = box[1].GetInt32();
                int right = box[2].GetInt32();
                int bottom = box[3].GetInt32();
                if (left < 0 || top < 0 || right <= left || bottom <= top || right > w || bottom > h)
                {
                    throw new ArgumentException("Invalid sprite content bounds.");
                }

                content = new(left, top, right - left, bottom - top);
            }

            IReadOnlyList<MapLibreSpriteStretch> stretchX = ReadStretch(value, "stretchX", w);
            IReadOnlyList<MapLibreSpriteStretch> stretchY = ReadStretch(value, "stretchY", h);
            charge = checked(charge + 1024 + (property.Name.Length * 2L) + (64L * (stretchX.Count + stretchY.Count)));
            if (charge > maxMetadataBytes)
            {
                throw new InvalidOperationException("Sprite metadata residency exceeded.");
            }

            var entry = new MapLibreSpriteEntry(new(x, y, w, h), (float)ratio, sdf, content, stretchX, stretchY);
            if (!entries.TryAdd(property.Name, entry))
            {
                throw new ArgumentException("Duplicate sprite identity.");
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new(width, height, entries, charge, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json))));
    }

    /// <summary>Partitions mixed metadata without changing coordinates, density, content or stretch regions.</summary>
    /// <param name="sdf">Select only SDF entries when true, only color entries otherwise.</param>
    /// <param name="maxMetadataBytes">Copied dictionary and conservative descriptor charge cap.</param>
    /// <param name="cancellationToken">Stop signal checked between bounded descriptors.</param>
    /// <returns>A homogeneous manifest sharing immutable descriptors; pixels remain separately owned.</returns>
    public MapLibreSpriteManifest SelectFormat(bool sdf, long maxMetadataBytes = 8 * 1024 * 1024, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (maxMetadataBytes < 512)
        {
            throw new ArgumentOutOfRangeException(nameof(maxMetadataBytes));
        }

        long charge = 512;
        var selected = new Dictionary<string, MapLibreSpriteEntry>(StringComparer.Ordinal);
        foreach ((string name, MapLibreSpriteEntry entry) in Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (entry.IsSdf != sdf)
            {
                continue;
            }

            charge = checked(charge + 1024 + (name.Length * 2L) + (64L * (entry.StretchX.Count + entry.StretchY.Count)));
            if (charge > maxMetadataBytes)
            {
                throw new InvalidOperationException("Sprite selection metadata capacity exceeded.");
            }

            selected.Add(name, entry);
        }

        string identity = Fingerprint + (sdf ? ":sdf-v1" : ":color-v1");
        return new(Width, Height, selected, charge, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity))));
    }

    /// <summary>Rebases descriptors to their tight integer bounding rectangle without changing logical sprite geometry.</summary>
    /// <param name="sourceRegion">Original atlas rectangle whose pixels form the rebased atlas.</param>
    /// <param name="maxMetadataBytes">Conservative copied descriptor budget.</param>
    /// <param name="cancellationToken">Preparation stop signal.</param>
    /// <returns>A cropped immutable manifest; empty selections reject.</returns>
    public MapLibreSpriteManifest CropToEntries(out Rect2D sourceRegion, long maxMetadataBytes = 8 * 1024 * 1024, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Entries.Count == 0 || maxMetadataBytes < 512)
        {
            throw new ArgumentException("Cropping requires nonempty bounded sprite metadata.");
        }

        int left = Width;
        int top = Height;
        int right = 0;
        int bottom = 0;
        foreach (MapLibreSpriteEntry entry in Entries.Values)
        {
            cancellationToken.ThrowIfCancellationRequested();
            left = Math.Min(left, (int)entry.Region.X);
            top = Math.Min(top, (int)entry.Region.Y);
            right = Math.Max(right, (int)(entry.Region.X + entry.Region.Width));
            bottom = Math.Max(bottom, (int)(entry.Region.Y + entry.Region.Height));
        }

        long charge = 512;
        var entries = new Dictionary<string, MapLibreSpriteEntry>(StringComparer.Ordinal);
        foreach ((string name, MapLibreSpriteEntry entry) in Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            charge = checked(charge + 1024 + (name.Length * 2L) + (64L * (entry.StretchX.Count + entry.StretchY.Count)));
            if (charge > maxMetadataBytes)
            {
                throw new InvalidOperationException("Cropped sprite metadata capacity exceeded.");
            }

            entries.Add(name, new(new(entry.Region.X - left, entry.Region.Y - top, entry.Region.Width, entry.Region.Height), entry.PixelRatio, entry.IsSdf, entry.Content, entry.StretchX, entry.StretchY));
        }

        sourceRegion = new(left, top, right - left, bottom - top);
        string identity = Fingerprint + ":crop-v1/" + left + "/" + top + "/" + right + "/" + bottom;
        return new(right - left, bottom - top, entries, charge, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity))));
    }

    private static IReadOnlyList<MapLibreSpriteStretch> ReadStretch(JsonElement entry, string name, int extent)
    {
        if (!entry.TryGetProperty(name, out JsonElement input))
        {
            return Array.Empty<MapLibreSpriteStretch>();
        }

        if (input.ValueKind != JsonValueKind.Array || input.GetArrayLength() > 256)
        {
            throw new ArgumentException("Sprite stretch range capacity exceeded.");
        }

        var output = new MapLibreSpriteStretch[input.GetArrayLength()];
        int previous = 0;
        int index = 0;
        foreach (JsonElement pair in input.EnumerateArray())
        {
            if (pair.ValueKind != JsonValueKind.Array || pair.GetArrayLength() != 2)
            {
                throw new ArgumentException("Sprite stretch requires coordinate pairs.");
            }

            int start = pair[0].GetInt32();
            int end = pair[1].GetInt32();
            if (start < previous || end <= start || end > extent)
            {
                throw new ArgumentException("Sprite stretch intervals must be sorted, disjoint and inside the image.");
            }

            output[index++] = new(start, end);
            previous = end;
        }

        return Array.AsReadOnly(output);
    }
}
