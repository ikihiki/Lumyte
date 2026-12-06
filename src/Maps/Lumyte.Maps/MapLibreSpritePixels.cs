using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Maps;

/// <summary>Owned immutable straight-alpha RGBA8 sprite pixels; no borrowed GPU resource or decoder is retained.</summary>
public sealed class MapLibreSpritePixels : IDisposable
{
    private readonly object _sync = new();
    private byte[]? _pixels;

    private MapLibreSpritePixels(MapLibreSpriteManifest manifest, byte[] pixels, string revision)
    {
        Manifest = manifest;
        _pixels = pixels;
        ContentRevision = revision;
    }

    /// <summary>Gets immutable atlas descriptors independent of pixel disposal.</summary>
    public MapLibreSpriteManifest Manifest { get; }

    /// <summary>Gets a revision including exact metadata, image dimensions and pixel bytes.</summary>
    public string ContentRevision { get; }

    /// <summary>Gets owned referenced pixel capacity, not a claim about runtime GC reclamation.</summary>
    public long ResidentPixelBytes
    {
        get
        {
            lock (_sync)
            {
                return _pixels?.LongLength ?? 0;
            }
        }
    }

    /// <summary>Copies already decoded pixels outside Record; input must not be concurrently modified during this call.</summary>
    /// <param name="manifest">Validated immutable atlas metadata.</param>
    /// <param name="rgba">Exact top-to-bottom, left-to-right RGBA8 straight-alpha bytes.</param>
    /// <param name="maxResidentBytes">Explicit capacity for pixels, retained manifest and64Ki preparation allowance.</param>
    /// <param name="cancellationToken">Stop signal checked between copy/hash chunks.</param>
    /// <returns>Independent CPU pixel owner, with no retained writable input or decoder.</returns>
    public static MapLibreSpritePixels Prepare(MapLibreSpriteManifest manifest, ReadOnlySpan<byte> rgba, long maxResidentBytes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        cancellationToken.ThrowIfCancellationRequested();
        long required = manifest.RequiredRgbaBytes;
        if (required != rgba.Length || checked(required + manifest.EstimatedMetadataBytes + 65536) > maxResidentBytes)
        {
            throw new ArgumentException("Sprite pixel length or preparation capacity is invalid.");
        }

        byte[] copied = new byte[rgba.Length];
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        string header = string.Create(CultureInfo.InvariantCulture, $"sprite-rgba8-v1|{manifest.Fingerprint}|{manifest.Width}/{manifest.Height}|");
        hash.AppendData(Encoding.UTF8.GetBytes(header));
        for (int offset = 0; offset < rgba.Length;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int count = Math.Min(65536, rgba.Length - offset);
            rgba.Slice(offset, count).CopyTo(copied.AsSpan(offset, count));
            hash.AppendData(copied.AsSpan(offset, count));
            offset += count;
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new(manifest, copied, Convert.ToHexString(hash.GetHashAndReset()));
    }

    /// <summary>Copies one physical format into its tight bounding atlas before upload, avoiding two full-size textures.</summary>
    /// <param name="sdf">True for SDF descriptors, false for color descriptors.</param>
    /// <param name="maxPreparationBytes">Original pixels/metadata, selection/rebased metadata, both temporary/output pixels and hashing allowance.</param>
    /// <param name="cancellationToken">Preparation stop signal checked between descriptors and rows.</param>
    /// <returns>Independent pixel owner with rebased atlas regions and unchanged logical names/layout.</returns>
    public MapLibreSpritePixels CropFormat(bool sdf, long maxPreparationBytes, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_sync)
        {
            byte[] pixels = _pixels ?? throw new ObjectDisposedException(nameof(MapLibreSpritePixels));
            long original = checked(pixels.LongLength + Manifest.EstimatedMetadataBytes + 65536);
            if (original >= maxPreparationBytes)
            {
                throw new InvalidOperationException("Sprite crop preparation capacity exceeded.");
            }

            MapLibreSpriteManifest selection = Manifest.SelectFormat(sdf, maxPreparationBytes - original, cancellationToken);
            long selected = checked(original + selection.EstimatedMetadataBytes);
            MapLibreSpriteManifest cropped = selection.CropToEntries(out Rect2D region, maxPreparationBytes - selected, cancellationToken);
            long charge = checked(selected + cropped.EstimatedMetadataBytes + (2 * cropped.RequiredRgbaBytes));
            if (charge > maxPreparationBytes)
            {
                throw new InvalidOperationException("Sprite crop pixel preparation capacity exceeded.");
            }

            byte[] output = new byte[checked((int)cropped.RequiredRgbaBytes)];
            int rowBytes = checked(cropped.Width * 4);
            for (int y = 0; y < cropped.Height; y++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int offset = checked(((((int)region.Y + y) * Manifest.Width) + (int)region.X) * 4);
                pixels.AsSpan(offset, rowBytes).CopyTo(output.AsSpan(y * rowBytes, rowBytes));
            }

            return Prepare(cropped, output, cropped.RequiredRgbaBytes + cropped.EstimatedMetadataBytes + 65536, cancellationToken);
        }
    }

    /// <summary>Copies an atlas for application-owned upload without exposing mutable storage.</summary>
    /// <param name="destination">At least RequiredRgbaBytes bytes.</param>
    /// <param name="cancellationToken">Stop signal checked between chunks.</param>
    public void CopyAtlasTo(Span<byte> destination, CancellationToken cancellationToken = default)
    {
        lock (_sync)
        {
            byte[] pixels = _pixels ?? throw new ObjectDisposedException(nameof(MapLibreSpritePixels));
            if (destination.Length < pixels.Length)
            {
                throw new ArgumentException("Destination is smaller than the atlas.");
            }

            for (int offset = 0; offset < pixels.Length;)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int count = Math.Min(65536, pixels.Length - offset);
                pixels.AsSpan(offset, count).CopyTo(destination.Slice(offset, count));
                offset += count;
            }
        }
    }

    /// <summary>Copies one exact sprite region, preserving raw channels including declared SDF data.</summary>
    /// <param name="name">Ordinal sprite name.</param>
    /// <param name="destination">At least region width*height*4 bytes; rows have no padding.</param>
    /// <param name="cancellationToken">Stop signal checked between rows.</param>
    public void CopySpriteTo(string name, Span<byte> destination, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(name);
        lock (_sync)
        {
            byte[] pixels = _pixels ?? throw new ObjectDisposedException(nameof(MapLibreSpritePixels));
            if (!Manifest.Entries.TryGetValue(name, out MapLibreSpriteEntry? entry))
            {
                throw new KeyNotFoundException("Unknown sprite identity.");
            }

            int width = (int)entry.Region.Width;
            int height = (int)entry.Region.Height;
            int required = checked(width * height * 4);
            if (destination.Length < required)
            {
                throw new ArgumentException("Destination is smaller than the sprite region.");
            }

            for (int row = 0; row < height; row++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int source = checked(((((int)entry.Region.Y + row) * Manifest.Width) + (int)entry.Region.X) * 4);
                pixels.AsSpan(source, width * 4).CopyTo(destination.Slice(row * width * 4, width * 4));
            }
        }
    }

    /// <summary>Stops reads and drops owned pixel references after current serialized copy finishes; idempotent.</summary>
    public void Dispose()
    {
        lock (_sync)
        {
            _pixels = null;
        }
    }
}
