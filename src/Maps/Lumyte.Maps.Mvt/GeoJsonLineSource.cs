using Lumyte.Resources;

namespace Lumyte.Maps.Mvt;

/// <summary>Read-only private memory source sharing an exact explicit GeoJSON registration, no network or background work.</summary>
/// <param name="registration">Exact host-owned immutable registration shared with source/stage.</param>
public sealed class GeoJsonLineSource(GeoJsonLineRegistration registration) : IResourceSource
{
    private readonly GeoJsonLineRegistration _registration = registration ?? throw new ArgumentNullException(nameof(registration));

    /// <inheritdoc />
    public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!_registration.Contains(id))
        {
            throw new FileNotFoundException("Content is outside this GeoJSON registration.");
        }

        return ValueTask.FromResult<ResourceSourceSnapshot>(new Snapshot(_registration, id));
    }

    /// <inheritdoc />
    public ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(_registration.Contains(id) ? _registration.SourceRevision : null);
    }

    internal sealed class Snapshot(GeoJsonLineRegistration registration, ResourceId id) : ResourceSourceSnapshot
    {
        private int _disposed;

        public override ResourceId Id => id;

        public override string Revision => registration.SourceRevision;

        public override long? Length => registration.Bytes.Length;

        public override bool CanReadRange => false;

        internal GeoJsonLineRegistration Registration => registration;

        internal ReadOnlyMemory<byte> Content
        {
            get
            {
                ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
                return registration.Bytes;
            }
        }

        public override ValueTask<Stream> OpenReadAsync(long offset = 0, long? length = null, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
            if (offset != 0 || length is not null)
            {
                throw new NotSupportedException("GeoJSON snapshots support complete reads only.");
            }

            return ValueTask.FromResult<Stream>(new MemoryStream(registration.Bytes, false));
        }

        public override ValueTask DisposeAsync()
        {
            Interlocked.Exchange(ref _disposed, 1);
            return ValueTask.CompletedTask;
        }
    }
}
