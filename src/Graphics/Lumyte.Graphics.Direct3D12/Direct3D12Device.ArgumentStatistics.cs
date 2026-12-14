namespace Lumyte.Graphics.Direct3D12;

/// <summary>Tracks internal argument table allocation and retention.</summary>
public sealed partial class Direct3D12Device
{
    private long _argumentTablesCreated;
    private long _argumentTablesDisposed;
    private long _argumentRegistrationsWritten;
    private long _argumentSnapshotsBuilt;
    private long _argumentBindingsBuilt;

    internal Direct3D12ArgumentStatistics ArgumentStatistics
    {
        get
        {
            ulong pages = 0, live = 0;
            if (_native != 0)
            {
                NativeMethods.ArgumentStats(Native, out pages, out live);
            }

            return new(Interlocked.Read(ref _argumentTablesCreated), Interlocked.Read(ref _argumentTablesDisposed), Interlocked.Read(ref _argumentRegistrationsWritten), Interlocked.Read(ref _argumentSnapshotsBuilt), Interlocked.Read(ref _argumentBindingsBuilt), pages, live);
        }
    }

    internal void CountArgumentTableCreated() => Interlocked.Increment(ref _argumentTablesCreated);

    internal void CountArgumentTableDisposed() => Interlocked.Increment(ref _argumentTablesDisposed);

    internal void CountArgumentRegistrationWritten() => Interlocked.Increment(ref _argumentRegistrationsWritten);

    internal void CountArgumentSnapshotBuilt() => Interlocked.Increment(ref _argumentSnapshotsBuilt);

    internal void CountArgumentBindingBuilt() => Interlocked.Increment(ref _argumentBindingsBuilt);
}
