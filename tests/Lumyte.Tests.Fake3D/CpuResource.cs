namespace Lumyte.Tests.Graphics;

internal abstract class CpuResource : IDisposable
{
    protected CpuResource(Fake3D owner)
    {
        owner.Check();
        Owner = owner;
        Id = ++owner.NextId;
        owner.Live++;
    }

    internal Fake3D Owner
    {
        get;
    }

    internal ulong Id
    {
        get;
    }

    internal bool Disposed
    {
        get;
        private set;
    }

    /// <inheritdoc/>
    public virtual void Dispose()
    {
        if (Disposed)
        {
            return;
        }

        Disposed = true;
        Owner.Live--;
    }

    internal void Check()
    {
        Owner.Check();
        ObjectDisposedException.ThrowIf(Disposed, this);
    }
}
