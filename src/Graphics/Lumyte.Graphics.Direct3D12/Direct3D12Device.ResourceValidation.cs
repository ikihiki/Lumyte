namespace Lumyte.Graphics.Direct3D12;

/// <summary>Tracks changes that invalidate cached shader-resource validation.</summary>
public sealed partial class Direct3D12Device
{
    private long _resourceValidationVersion;

    // A resource can become invalid without changing its ArgumentTable slot. Keep
    // disposal and CPU mapping transitions in the cache identity as well.
    internal long ResourceValidationVersion => Interlocked.Read(ref _resourceValidationVersion);

    internal void InvalidateResourceValidation() => Interlocked.Increment(ref _resourceValidationVersion);
}
