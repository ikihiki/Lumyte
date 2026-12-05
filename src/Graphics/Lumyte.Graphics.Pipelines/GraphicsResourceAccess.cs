using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Declares fixed resource accesses used by dependency and barrier analysis.</summary>
public sealed record GraphicsResourceAccess
{
    /// <summary>Initializes a new instance of the <see cref="GraphicsResourceAccess"/> class.</summary>
    /// <param name="field">The exact schema field.</param>
    /// <param name="kind">The access kind.</param>
    /// <param name="state">The texture state.</param>
    /// <param name="scope">The synchronization scope.</param>
    /// <param name="range">The exact range.</param>
    /// <param name="discard">Whether all contents are overwritten.</param>
    public GraphicsResourceAccess(GraphicsResourceField field, GraphicsAccessKind kind, TextureState state, BarrierScope scope, GraphicsResourceRange range, bool discard = false)
    {
        Field = field;
        Kind = kind;
        State = state;
        Scope = scope;
        Range = range;
        Discard = discard;
    }

    /// <summary>Gets the exact schema field.</summary>
    public GraphicsResourceField Field { get; }

    /// <summary>Gets the access kind.</summary>
    public GraphicsAccessKind Kind { get; }

    /// <summary>Gets the texture state.</summary>
    public TextureState State { get; }

    /// <summary>Gets the synchronization scope.</summary>
    public BarrierScope Scope { get; }

    /// <summary>Gets the exact range.</summary>
    public GraphicsResourceRange Range { get; }

    /// <summary>Gets a value indicating whether the whole resource is overwritten.</summary>
    public bool Discard { get; }
}
