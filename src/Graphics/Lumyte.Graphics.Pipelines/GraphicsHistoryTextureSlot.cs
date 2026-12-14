namespace Lumyte.Graphics.Pipelines;

/// <summary>Identifies one history image declaration, not a native allocation.</summary>
public readonly struct GraphicsHistoryTextureSlot
{
    internal GraphicsHistoryTextureSlot(object layout, int index)
    {
        (Layout, Index) = (layout, index);
    }

    internal object? Layout
    {
        get;
    }

    internal int Index
    {
        get;
    }
}
