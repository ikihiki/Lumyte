using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>A borrowed history image and its predicted initial state.</summary>
public readonly struct GraphicsHistoryTexture
{
    private readonly IGraphicsTexture? _texture;

    internal GraphicsHistoryTexture(IGraphicsTexture texture, TextureState state, BarrierScope scope)
    {
        (_texture, State, Scope) = (texture, state, scope);
    }

    /// <summary>Gets a value indicating whether gets whether an image is present.</summary>
    public bool HasValue => _texture is not null;

    /// <summary>Gets the borrowed image, rejecting an absent first-frame history.</summary>
    public IGraphicsTexture Texture => _texture ?? throw new InvalidOperationException("History has no value.");

    /// <summary>Gets the state predicted by the preceding successful recording.</summary>
    public TextureState State
    {
        get;
    }

    /// <summary>Gets the preceding recording's final access scope.</summary>
    public BarrierScope Scope
    {
        get;
    }
}
