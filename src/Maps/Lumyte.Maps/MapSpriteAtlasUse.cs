using Lumyte.Graphics.Abstractions;

namespace Lumyte.Maps;

/// <summary>Explicit atlas lifetime reservation covering recording, preparation and at most one consuming submission.</summary>
/// <remarks>Cached styles/draw lists may be used only under a live lease. Retire before disposing the submission handle.</remarks>
public sealed class MapSpriteAtlasUse : IDisposable
{
    private readonly MapSpriteAtlasOwner _owner;

    internal MapSpriteAtlasUse(MapSpriteAtlasOwner owner)
    {
        _owner = owner;
    }

    /// <summary>Gets borrowed sprite descriptors valid only while this use remains live.</summary>
    public IReadOnlyDictionary<string, MapPreparedSprite> Sprites => _owner.Catalog(this);

    internal bool Retired { get; set; }

    internal IGraphicsSubmission? Submission { get; set; }

    /// <summary>Attaches the consuming submission before this use can be released; the caller still owns the handle.</summary>
    /// <param name="submission">Keep alive until Retire; cancelling a wait does not confirm completion.</param>
    public void AttachSubmission(IGraphicsSubmission submission) => _owner.Attach(this, submission);

    /// <summary>Releases unsubmitted or confirmed-completed use; pending/failed/disposed submissions keep the owner pinned.</summary>
    public void Retire() => _owner.Retire(this);

    /// <summary>Retires this use; throws rather than releasing an unconfirmed submitted atlas.</summary>
    public void Dispose() => Retire();
}
