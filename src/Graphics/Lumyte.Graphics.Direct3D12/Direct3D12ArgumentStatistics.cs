namespace Lumyte.Graphics.Direct3D12;

internal readonly record struct Direct3D12ArgumentStatistics(long TablesCreated, long TablesDisposed, long RegistrationsWritten, long SnapshotsBuilt, long BindingsBuilt, ulong HeapPages, ulong LiveBindings);
