using System.Diagnostics.CodeAnalysis;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>Coordinates bounded completed images and immutable frame reads without depending on UI or a render graph.</summary>
/// <remarks>Serialize owner operations. Producers reserve before allocation and publish only completed images on the owner.</remarks>
/// <typeparam name="TKey">Stable content identity; translations do not change this key.</typeparam>
public sealed class DrawingVirtualSurface2D<TKey> : IDisposable
    where TKey : notnull
{
    private readonly DrawingImageBudget2D _budget;
    private readonly int _maxEntries;
    private readonly long _maxCachedBytes;
    private readonly Dictionary<TKey, Entry> _entries = [];
    private readonly HashSet<DrawingVirtualImage2D> _images = new(ReferenceEqualityComparer.Instance);
    private Dictionary<TKey, DrawingVirtualRequest2D<TKey>> _demand = [];
    private DrawingVirtualRequest2D<TKey>[] _orderedDemand = [];
    private long _residentBytes;
    private long _sequence;
    private bool _retiring;

    /// <summary>Initializes a new instance of the <see cref="DrawingVirtualSurface2D{TKey}"/> class.</summary>
    /// <param name="maxImageBytes">Combined charge bound including reservations and retired frame pins.</param>
    /// <param name="maxEntries">Maximum entries and bounded demand descriptors.</param>
    public DrawingVirtualSurface2D(long maxImageBytes, int maxEntries = 256)
        : this(new DrawingImageBudget2D(maxImageBytes), maxEntries, maxImageBytes)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="DrawingVirtualSurface2D{TKey}"/> class sharing an image ledger.</summary>
    /// <param name="budget">Shared bound across active generations and retired frames.</param>
    /// <param name="maxEntries">Maximum cache and demand entries.</param>
    /// <param name="maxCachedBytes">Local completed-cache charge cap, separate from the shared total.</param>
    public DrawingVirtualSurface2D(DrawingImageBudget2D budget, int maxEntries, long maxCachedBytes)
    {
        ArgumentNullException.ThrowIfNull(budget);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxEntries);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxCachedBytes);
        _budget = budget;
        _maxEntries = maxEntries;
        _maxCachedBytes = Math.Min(maxCachedBytes, budget.MaxBytes);
    }

    /// <summary>Gets combined reservations, resident images and retired frame pins.</summary>
    public long ChargedBytes => _budget.ChargedBytes;

    /// <summary>Gets this cache's completed-image charge, excluding retired pins and producer reservations.</summary>
    public long ResidentBytes => _residentBytes;

    /// <summary>Gets the number of cached completed images.</summary>
    public int Count => _entries.Count;

    /// <summary>Replaces bounded demand transactionally without invalidating reusable translated images.</summary>
    /// <param name="requests">Unique content keys in painter order, including preload requests.</param>
    public void Update(IReadOnlyList<DrawingVirtualRequest2D<TKey>> requests)
    {
        ObjectDisposedException.ThrowIf(_retiring, this);
        ArgumentNullException.ThrowIfNull(requests);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(requests.Count, _maxEntries);
        var next = new Dictionary<TKey, DrawingVirtualRequest2D<TKey>>();
        DrawingVirtualRequest2D<TKey>[] ordered = requests.ToArray();
        foreach (DrawingVirtualRequest2D<TKey> request in ordered)
        {
            ArgumentNullException.ThrowIfNull(request);
            ArgumentNullException.ThrowIfNull(request.Key);
            if (!Valid(request.Destination) || !Valid(request.Clip))
            {
                throw new ArgumentException("Placements and clips must be finite nonnegative rectangles.", nameof(requests));
            }

            if (!next.TryAdd(request.Key, request))
            {
                throw new ArgumentException("Demand keys must be unique.", nameof(requests));
            }
        }

        _demand = next;
        _orderedDemand = ordered;
    }

    /// <summary>Evicts unprotected cache owners before reserving producer storage; pinned images remain charged.</summary>
    /// <param name="bytes">Positive peak image charge to reserve before allocation.</param>
    /// <returns>A producer reservation or null when protected or pinned storage prevents admission.</returns>
    public DrawingImageReservation2D? TryReserve(long bytes)
    {
        ObjectDisposedException.ThrowIf(_retiring, this);
        if (bytes > _maxCachedBytes)
        {
            return null;
        }

        while (bytes > _maxCachedBytes - _residentBytes && Evict())
        {
        }

        if (bytes > _maxCachedBytes - _residentBytes)
        {
            return null;
        }

        DrawingImageReservation2D? reservation;
        while ((reservation = _budget.TryReserve(bytes)) is null && Evict())
        {
        }

        return reservation;
    }

    /// <summary>Adopts an exactly current completed image; rejection leaves ownership with the producer.</summary>
    /// <param name="key">The stable rendering key.</param>
    /// <param name="revision">The producing content and rasterization revision.</param>
    /// <param name="image">Completed image from this surface's reservation.</param>
    /// <returns>Whether ownership transferred to the cache.</returns>
    public bool TryPublish(TKey key, long revision, DrawingVirtualImage2D image)
    {
        ObjectDisposedException.ThrowIf(_retiring, this);
        ArgumentNullException.ThrowIfNull(image);
        if (!image.BelongsTo(_budget))
        {
            throw new ArgumentException("Image reservations must belong to this surface.", nameof(image));
        }

        if (!_demand.TryGetValue(key, out DrawingVirtualRequest2D<TKey>? request) || request.Revision != revision)
        {
            return false;
        }

        if (_images.Contains(image) && (!_entries.TryGetValue(key, out Entry? same) || !ReferenceEquals(same.Image, image)))
        {
            throw new ArgumentException("A cache image cannot have multiple owning entries.", nameof(image));
        }

        if (_entries.TryGetValue(key, out Entry? prior))
        {
            if (ReferenceEquals(prior.Image, image))
            {
                return prior.Revision == revision;
            }

            prior.Image.Dispose();
            _images.Remove(prior.Image);
            _residentBytes -= prior.Image.ChargedBytes;
            _entries.Remove(key);
        }

        while ((_entries.Count >= _maxEntries || image.ChargedBytes > _maxCachedBytes - _residentBytes) && Evict())
        {
        }

        if (_entries.Count >= _maxEntries || image.ChargedBytes > _maxCachedBytes - _residentBytes)
        {
            return false;
        }

        _entries.Add(key, new(revision, image, ++_sequence));
        _images.Add(image);
        _residentBytes += image.ChargedBytes;
        return true;
    }

    /// <summary>Checks exact image identity without altering eviction order.</summary>
    /// <param name="key">The stable key.</param>
    /// <param name="revision">The producing revision.</param>
    /// <returns>Whether that completed image is cached.</returns>
    public bool Contains(TKey key, long revision) => _entries.TryGetValue(key, out Entry? entry) && entry.Revision == revision;

    /// <summary>Looks up exactly current content without conflating placement with image identity.</summary>
    /// <param name="key">The stable key.</param>
    /// <param name="revision">The exact producing revision.</param>
    /// <param name="image">Borrowed completed image until the next owner mutation.</param>
    /// <returns>Whether the image is ready.</returns>
    public bool TryGet(TKey key, long revision, [NotNullWhen(true)] out DrawingVirtualImage2D? image)
    {
        ObjectDisposedException.ThrowIf(_retiring, this);
        if (_entries.TryGetValue(key, out Entry? entry) && entry.Revision == revision)
        {
            entry.Age = ++_sequence;
            image = entry.Image;
            return true;
        }

        image = null;
        return false;
    }

    /// <summary>Pins all ready visible images in demand order; missing items are not fabricated.</summary>
    /// <returns>An owned immutable presentation frame.</returns>
    public DrawingVirtualFrame2D AcquireFrame()
    {
        ObjectDisposedException.ThrowIf(_retiring, this);
        var placements = new List<DrawingVirtualImagePlacement2D>();
        int missing = 0;
        foreach (DrawingVirtualRequest2D<TKey> request in _orderedDemand)
        {
            if (!request.Visible)
            {
                continue;
            }

            if (TryGet(request.Key, request.Revision, out DrawingVirtualImage2D? image))
            {
                placements.Add(new(image, request.Destination, request.Clip));
            }
            else
            {
                missing++;
            }
        }

        return new(placements, missing);
    }

    /// <summary>Retires cache ownership; outstanding producer reservations and frames remain charged and alive.</summary>
    public void Dispose()
    {
        _retiring = true;
        while (_entries.Count != 0)
        {
            KeyValuePair<TKey, Entry> entry = _entries.First();
            entry.Value.Image.Dispose();
            _images.Remove(entry.Value.Image);
            _residentBytes -= entry.Value.Image.ChargedBytes;
            _entries.Remove(entry.Key);
        }

        _demand.Clear();
        _orderedDemand = [];
    }

    private static bool Valid(Rect2D rectangle)
        => float.IsFinite(rectangle.X) && float.IsFinite(rectangle.Y) && float.IsFinite(rectangle.Width) && float.IsFinite(rectangle.Height)
            && rectangle.Width >= 0 && rectangle.Height >= 0 && float.IsFinite(rectangle.X + rectangle.Width) && float.IsFinite(rectangle.Y + rectangle.Height);

    private bool Evict()
    {
        KeyValuePair<TKey, Entry>? oldest = null;
        foreach (KeyValuePair<TKey, Entry> entry in _entries)
        {
            bool protectedImage = _demand.TryGetValue(entry.Key, out DrawingVirtualRequest2D<TKey>? request) && request.Visible && request.Revision == entry.Value.Revision;
            if (!protectedImage && (oldest is null || entry.Value.Age < oldest.Value.Value.Age))
            {
                oldest = entry;
            }
        }

        if (oldest is not { } selected)
        {
            return false;
        }

        selected.Value.Image.Dispose();
        _images.Remove(selected.Value.Image);
        _residentBytes -= selected.Value.Image.ChargedBytes;
        _entries.Remove(selected.Key);
        return true;
    }

    private sealed class Entry(long revision, DrawingVirtualImage2D image, long age)
    {
        internal long Revision { get; } = revision;

        internal DrawingVirtualImage2D Image { get; } = image;

        internal long Age { get; set; } = age;
    }
}
