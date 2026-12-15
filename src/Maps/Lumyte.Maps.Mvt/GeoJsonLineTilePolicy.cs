using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Lumyte.Maps.Mvt;

/// <summary>Immutable finite single-zoom tile universe and clip-buffer policy; host-owned, no worker or source bytes.</summary>
public sealed class GeoJsonLineTilePolicy
{
    /// <summary>Initializes a new instance of the <see cref="GeoJsonLineTilePolicy"/> class.</summary>
    /// <param name="tiles">One to256 unique normalized XYZ tiles, all at the same zoom0..16.</param>
    /// <param name="buffer">Nonnegative tile-coordinate clip buffer, at most one extent within signed coordinates.</param>
    /// <param name="cancellationToken">Checked before bounded snapshot/hash work and through enumeration.</param>
    public GeoJsonLineTilePolicy(IReadOnlyList<MapTileId> tiles, int buffer = 0, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        cancellationToken.ThrowIfCancellationRequested();
        if (tiles.Count is < 1 or > 256)
        {
            throw new ArgumentOutOfRangeException(nameof(tiles));
        }

        var snapshot = new MapTileId[tiles.Count];
        for (int i = 0; i < snapshot.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            snapshot[i] = tiles[i].Normalize();
            if (snapshot[i].Zoom > 16 || snapshot[i].Zoom != snapshot[0].Zoom)
            {
                throw new ArgumentException("Finite GeoJSON tiles require one zoom in0..16.", nameof(tiles));
            }
        }

        Array.Sort(snapshot, (a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));
        for (int i = 1; i < snapshot.Length; i++)
        {
            if (snapshot[i] == snapshot[i - 1])
            {
                throw new ArgumentException("Duplicate normalized tile.", nameof(tiles));
            }
        }

        Zoom = snapshot[0].Zoom;
        uint extent = GeoJsonLinePreparation.WorldExtent >> Zoom;
        if (buffer < 0 || buffer > Math.Min(extent, int.MaxValue - (long)extent))
        {
            throw new ArgumentOutOfRangeException(nameof(buffer));
        }

        Buffer = buffer;
        Tiles = Array.AsReadOnly(snapshot);
        string identity = string.Create(CultureInfo.InvariantCulture, $"geojson-clip-v1/{Zoom}/{buffer}/")
            + string.Join(";", snapshot.Select(tile => string.Create(CultureInfo.InvariantCulture, $"{tile.X}/{tile.Y}")));
        Fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>Gets the immutable normalized canonical finite universe.</summary>
    public IReadOnlyList<MapTileId> Tiles { get; }

    /// <summary>Gets the single source zoom.</summary>
    public int Zoom { get; }

    /// <summary>Gets the admitted clip buffer in tile coordinates.</summary>
    public int Buffer { get; }

    /// <summary>Gets complete finite-universe/zoom/buffer/clip-version identity.</summary>
    public string Fingerprint { get; }

    internal long AddressBytes(string dataSet, string version) => 16384 + (Tiles.Count * (2048L + (64L * (dataSet.Length + version.Length))));
}
