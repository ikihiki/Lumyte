using System.Security.Cryptography;
using Lumyte.Resources;

namespace Lumyte.Maps.Mvt;

/// <summary>Owns immutable, bounded copies of explicitly registered uncompressed MVT tiles. No filesystem or HTTP is used.</summary>
public sealed class InMemoryMvtRegistration
{
    private readonly LocalMvtRegistration _identity;
    private readonly Dictionary<ResourceId, Entry> _tiles = [];

    /// <summary>Initializes a new instance of the <see cref="InMemoryMvtRegistration"/> class.</summary>
    /// <param name="dataSetId">Dataset identity.</param>
    /// <param name="contentVersion">Immutable application content version.</param>
    /// <param name="profile">Shared input and decoder limits.</param>
    /// <param name="tiles">Tile bytes copied only after validating every tile's input and reservation limits.</param>
    /// <param name="maxResidentBytes">Aggregate private payload and conservative metadata reservation; excludes caller storage and decoder work.</param>
    /// <param name="maxEntries">Finite registration count from1 to4096.</param>
    /// <param name="cancellationToken">Checked before admission and between payload copies; no partial registration is published.</param>
    public InMemoryMvtRegistration(string dataSetId, string contentVersion, MapTileLoadProfile profile, IReadOnlyDictionary<MapTileId, ReadOnlyMemory<byte>> tiles, long maxResidentBytes = 64 * 1024 * 1024, int maxEntries = 4096, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        if (maxResidentBytes < 2048 || maxEntries is < 1 or > 4096)
        {
            throw new ArgumentOutOfRangeException(nameof(maxResidentBytes));
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (tiles.Count > maxEntries)
        {
            throw new InvalidDataException("Memory registration entry capacity exceeded before copying.");
        }

        _identity = new(dataSetId, contentVersion, profile, new Dictionary<MapTileId, string>());

        // Preflight the entire registration before taking any payload copies. Caller must
        // serialize mutation of the supplied dictionary and buffers during construction.
        var ids = new HashSet<ResourceId>();
        long reserved = 2048;
        foreach (KeyValuePair<MapTileId, ReadOnlyMemory<byte>> pair in tiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (ids.Count == maxEntries)
            {
                throw new InvalidDataException("Memory registration entry capacity exceeded before copying.");
            }

            reserved = Reserve(reserved, pair.Value.Length, maxResidentBytes);
            if (!ids.Add(GetKey(pair.Key).Address.Id))
            {
                throw new ArgumentException("Duplicate normalized tile identity.", nameof(tiles));
            }

            ValidateLength(pair.Value.Length, profile);
        }

        reserved = 2048;
        foreach (KeyValuePair<MapTileId, ReadOnlyMemory<byte>> pair in tiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_tiles.Count == maxEntries)
            {
                throw new InvalidDataException("Memory registration entry capacity changed during copying.");
            }

            reserved = Reserve(reserved, pair.Value.Length, maxResidentBytes);
            ValidateLength(pair.Value.Length, profile);
            byte[] bytes = pair.Value.ToArray();
            _tiles.Add(GetKey(pair.Key).Address.Id, new(bytes, Convert.ToHexString(SHA256.HashData(bytes))));
        }

        cancellationToken.ThrowIfCancellationRequested();
        EstimatedResidentBytes = reserved;
    }

    /// <summary>Gets conservative aggregate payload/container charges, not a CLR RSS guarantee.</summary>
    public long EstimatedResidentBytes { get; }

    /// <summary>Gets the immutable data set identity.</summary>
    public string DataSetId => _identity.DataSetId;

    /// <summary>Gets the immutable content version.</summary>
    public string ContentVersion => _identity.ContentVersion;

    /// <summary>Gets the shared immutable profile.</summary>
    public MapTileLoadProfile Profile => _identity.Profile;

    /// <summary>Creates a normalized CPU key with content, decoder and profile identity.</summary>
    /// <param name="tile">XYZ tile ID.</param>
    /// <returns>The registered tile key.</returns>
    public ResourceKey<MapTileContent> GetKey(MapTileId tile) => _identity.GetKey(tile);

    internal Entry Resolve(ResourceId id) => _tiles.TryGetValue(id, out Entry? entry) ? entry : throw new FileNotFoundException("Tile is not in this memory registration.");

    internal void Validate(ResourceAddress address)
    {
        Resolve(address.Id);
        if (address.Variant != _identity.Variant || address.Subresource.Length != 0)
        {
            throw new InvalidOperationException("Tile address does not match its registered profile and decoder.");
        }
    }

    private static long Reserve(long reserved, int length, long limit)
    {
        // Payload allocation alignment, revision string, dictionary/identity entries and admission scratch.
        long charge = ((length + 31L) & ~7L) + 2048;
        if (charge > limit - reserved)
        {
            throw new InvalidDataException("Aggregate memory registration reservation exceeded before copying.");
        }

        return reserved + charge;
    }

    private static void ValidateLength(int length, MapTileLoadProfile profile)
    {
        if (length > profile.MaxInputBytes || ((length + 31L) & ~7L) + 512 > profile.MaxReservationBytesPerTile)
        {
            throw new InvalidDataException("Memory input capacity exceeded before copying.");
        }
    }

    internal sealed record Entry(byte[] Bytes, string Revision);
}
