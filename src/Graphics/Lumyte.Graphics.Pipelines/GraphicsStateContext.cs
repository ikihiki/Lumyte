namespace Lumyte.Graphics.Pipelines;

/// <summary>Provides history access only during one recording invocation.</summary>
public sealed class GraphicsStateContext
{
    private readonly GraphicsSessionLayout _layout;
    private readonly GraphicsHistoryTexture[] _reads;
    private readonly GraphicsHistoryTexture[] _writes;

    private bool _closed;

    internal GraphicsStateContext(GraphicsSessionLayout layout, GraphicsHistoryTexture[] reads, GraphicsHistoryTexture[] writes)
    {
        (_layout, _reads, _writes) = (layout, reads, writes);
        Written = new bool[reads.Length];
    }

    internal bool[] Written
    {
        get;
    }

    /// <summary>Reads the preceding published image without observing this invocation's writes.</summary>
    /// <returns>The completed operation or declared value.</returns>
    /// <param name="slot">A slot from this session layout.</param>
    public GraphicsHistoryTexture Read(GraphicsHistoryTextureSlot slot)
    {
        Check(slot);
        return _reads[slot.Index];
    }

    /// <summary>Gets a preallocated destination distinct from the published image.</summary>
    /// <returns>The completed operation or declared value.</returns>
    /// <param name="slot">A slot from this session layout.</param>
    public GraphicsHistoryTexture WriteTarget(GraphicsHistoryTextureSlot slot)
    {
        Check(slot);
        Written[slot.Index] = true;
        return _writes[slot.Index];
    }

    internal void Close() => _closed = true;

    private void Check(GraphicsHistoryTextureSlot slot)
    {
        if (_closed)
        {
            throw new InvalidOperationException("History context is closed.");
        }

        if (!ReferenceEquals(slot.Layout, _layout.Identity))
        {
            throw new ArgumentException("History slot belongs to another layout.", nameof(slot));
        }
    }
}
