using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Describes an immutable whole resource, element range or texture view.</summary>
public sealed record GraphicsResourceRange
{
    /// <summary>Initializes a new instance of the <see cref="GraphicsResourceRange"/> class for buffer elements.</summary>
    /// <param name="offset">The first element.</param>
    /// <param name="count">The positive element count.</param>
    public GraphicsResourceRange(ulong offset, ulong count)
    {
        ArgumentOutOfRangeException.ThrowIfZero(count);
        _ = checked(offset + count);
        Offset = offset;
        Count = count;
    }

    /// <summary>Initializes a new instance of the <see cref="GraphicsResourceRange"/> class for a texture view.</summary>
    /// <param name="view">The exact immutable view recipe.</param>
    public GraphicsResourceRange(TextureViewDesc view)
    {
        ArgumentNullException.ThrowIfNull(view);
        View = view with { };
    }

    private GraphicsResourceRange()
    {
    }

    /// <summary>Gets the whole-resource range.</summary>
    public static GraphicsResourceRange Whole { get; } = new();

    internal ulong Offset { get; }

    internal ulong? Count { get; }

    internal TextureViewDesc? View { get; }
}
