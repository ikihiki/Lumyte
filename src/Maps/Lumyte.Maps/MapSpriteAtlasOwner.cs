using System.Collections.ObjectModel;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Maps;

/// <summary>Owns an already uploaded atlas until every explicit recording/submission use has retired.</summary>
public sealed class MapSpriteAtlasOwner : IAsyncDisposable
{
    private readonly IGraphicsTexture _texture;
    private readonly IGraphicsTextureView _view;
    private readonly IGraphicsSampler _sampler;
    private readonly IReadOnlyDictionary<string, MapPreparedSprite> _sprites;
    private readonly int _maxUses;
    private readonly object _sync = new();
    private readonly TaskCompletionSource _drained = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _uses;
    private bool _stopping;
    private bool _viewDisposed;
    private bool _samplerDisposed;
    private bool _textureDisposed;
    private Task? _disposeTask;

    private MapSpriteAtlasOwner(IGraphicsTexture texture, IGraphicsTextureView view, IGraphicsSampler sampler, IReadOnlyDictionary<string, MapPreparedSprite> sprites, int maxUses)
    {
        _texture = texture;
        _view = view;
        _sampler = sampler;
        _sprites = sprites;
        _maxUses = maxUses;
    }

    /// <summary>Gets a value indicating whether all adopted graphics resources have been released.</summary>
    public bool IsStopped
    {
        get
        {
            lock (_sync)
            {
                return _textureDisposed;
            }
        }
    }

    /// <summary>Adopts exclusive ownership only after successful validation; upload must already be completed.</summary>
    /// <param name="texture">Exclusive atlas allocation, outliving all consuming GPU work.</param>
    /// <param name="view">Exclusive sampled view of this exact texture.</param>
    /// <param name="sampler">Exclusive noncomparison sampler.</param>
    /// <param name="manifest">Prepared non-SDF descriptors fitting the sampled view.</param>
    /// <param name="maxUses">Nonqueued recording/submission lease cap, from1 to4096.</param>
    /// <returns>The sole resource owner. On failure all arguments remain caller-owned and undisposed.</returns>
    public static MapSpriteAtlasOwner AdoptUploaded(IGraphicsTexture texture, IGraphicsTextureView view, IGraphicsSampler sampler, MapLibreSpriteManifest manifest, int maxUses = 64)
        => AdoptCore(texture, view, sampler, manifest, null, maxUses);

    /// <summary>Adopts an already uploaded all-SDF linear atlas with explicit encoder parameters.</summary>
    /// <param name="texture">Exclusive completed-upload allocation.</param>
    /// <param name="view">Exclusive sampled view of this texture.</param>
    /// <param name="sampler">Exclusive sampler retained with the borrowed image; SDF reconstruction always filters linearly.</param>
    /// <param name="manifest">All entries must explicitly declare sdf.</param>
    /// <param name="encoding">Application-verified encoded range and contour.</param>
    /// <param name="maxUses">Nonqueued use capacity.</param>
    /// <returns>An owner with unchanged stop/drain/submission-retirement contracts; failure transfers nothing.</returns>
    public static MapSpriteAtlasOwner AdoptSdfUploaded(IGraphicsTexture texture, IGraphicsTextureView view, IGraphicsSampler sampler, MapLibreSpriteManifest manifest, MapSpriteSdfEncoding encoding, int maxUses = 64)
    {
        ArgumentNullException.ThrowIfNull(encoding);
        return AdoptCore(texture, view, sampler, manifest, encoding, maxUses);
    }

    /// <summary>Reserves atlas lifetime before recording/preparation; no new lease is admitted after stop starts.</summary>
    /// <returns>A use that must retire after its consuming submission completes, or before any submission if abandoned.</returns>
    public MapSpriteAtlasUse BeginUse()
    {
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_stopping, this);
            if (_uses >= _maxUses)
            {
                throw new InvalidOperationException("Atlas use capacity exceeded; uses are not queued.");
            }

            var use = new MapSpriteAtlasUse(this);
            _uses++;
            return use;
        }
    }

    /// <summary>Stops admission and waits for explicit uses; releases view, sampler, then texture with retryable progress.</summary>
    /// <returns>Completion only after all uses retire and adopted resources release.</returns>
    public ValueTask DisposeAsync()
    {
        lock (_sync)
        {
            if (_disposeTask is null || (_disposeTask.IsFaulted || _disposeTask.IsCanceled))
            {
                _disposeTask = DisposeCoreAsync();
            }

            return new(_disposeTask);
        }
    }

    internal IReadOnlyDictionary<string, MapPreparedSprite> Catalog(MapSpriteAtlasUse use)
    {
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(use.Retired, use);
            return _sprites;
        }
    }

    internal void Attach(MapSpriteAtlasUse use, IGraphicsSubmission submission)
    {
        ArgumentNullException.ThrowIfNull(submission);
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(use.Retired, use);
            if (use.Submission is not null || submission.Status == SubmissionStatus.Disposed)
            {
                throw new InvalidOperationException("One live consuming submission must be attached exactly once.");
            }

            use.Submission = submission;
        }
    }

    internal void Retire(MapSpriteAtlasUse use)
    {
        lock (_sync)
        {
            if (use.Retired)
            {
                return;
            }

            if (use.Submission is { Status: not SubmissionStatus.Completed })
            {
                throw new InvalidOperationException("Atlas use cannot retire before confirmed submission completion.");
            }

            use.Retired = true;
            _uses--;
            if (_stopping && _uses == 0)
            {
                _drained.TrySetResult();
            }
        }
    }

    private static MapSpriteAtlasOwner AdoptCore(IGraphicsTexture texture, IGraphicsTextureView view, IGraphicsSampler sampler, MapLibreSpriteManifest manifest, MapSpriteSdfEncoding? encoding, int maxUses)
    {
        ArgumentNullException.ThrowIfNull(texture);
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(sampler);
        ArgumentNullException.ThrowIfNull(manifest);
        if (!ReferenceEquals(view.Texture, texture) || maxUses is < 1 or > 4096)
        {
            throw new ArgumentException("Atlas view ownership or use capacity is invalid.");
        }

        var image = new Image2D(view, sampler);
        var sprites = new Dictionary<string, MapPreparedSprite>(StringComparer.Ordinal);
        foreach ((string name, MapLibreSpriteEntry entry) in manifest.Entries)
        {
            sprites.Add(name, encoding is null ? new(image, entry) : MapPreparedSprite.CreateSdf(image, entry, encoding));
        }

        return new(texture, view, sampler, new ReadOnlyDictionary<string, MapPreparedSprite>(sprites), maxUses);
    }

    private async Task DisposeCoreAsync()
    {
        _stopping = true;
        if (_uses == 0)
        {
            _drained.TrySetResult();
        }

        await _drained.Task.ConfigureAwait(false);
        lock (_sync)
        {
            if (!_viewDisposed)
            {
                _view.Dispose();
                _viewDisposed = true;
            }

            if (!_samplerDisposed)
            {
                _sampler.Dispose();
                _samplerDisposed = true;
            }

            if (!_textureDisposed)
            {
                _texture.Dispose();
                _textureDisposed = true;
            }
        }
    }
}
