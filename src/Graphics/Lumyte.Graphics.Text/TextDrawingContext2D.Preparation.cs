using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Graphics.Text;

/// <summary>Queues and publishes complete 2D drawings for shaped text.</summary>
public sealed partial class TextDrawingContext2D
{
    private const int MaxPublicationsPerAdvance = 128;
    private static readonly GlyphRunStyle2D _defaultStyle = new();
    private readonly Dictionary<PreparationKey, PendingDrawing> _pendingDrawings = [];
    private readonly Dictionary<PreparationKey, PreparedDrawing> _preparedDrawings = [];
    private readonly Queue<PreparationKey> _publicationOrder = [];
    private readonly List<Task> _generationWaits = [];

    /// <summary>Queues a shaped run and its assets for publication by <see cref="AdvanceAsync"/>.</summary>
    /// <param name="run">Immutable shaped text.</param>
    /// <param name="physicalScale">Positive finite run-to-pixel scale.</param>
    /// <param name="style">Optional round halo.</param>
    /// <remarks>If the preparation queue is full, retry after advancing it. A ready or queued request is reused.</remarks>
    public void Prepare(GlyphRun2D run, float physicalScale = 1, GlyphRunStyle2D? style = null)
        => RequestDrawing(run, physicalScale, style, null);

    /// <summary>Creates an independent group of drawing requests for one tile, row or other item.</summary>
    /// <returns>A caller-owned batch sharing this context's bounded queue and atlas.</returns>
    public TextDrawingBatch2D BeginPreparationBatch()
    {
        CheckActive();
        return new(this);
    }

    /// <summary>Publishes all drawing requests currently accepted by this context.</summary>
    /// <param name="cancellationToken">Cancels only this wait and leaves unfinished requests queued.</param>
    /// <returns>Completion when no accepted requests remain pending.</returns>
    /// <remarks>Await before another operation on this context. The queue and published cache are bounded.
    /// Use TryGetDrawing to check availability, including previously cached runs and requests refused when the queue was full.</remarks>
    public ValueTask CompletePendingDrawingsAsync(CancellationToken cancellationToken = default)
        => CompleteRequestsAsync(null, cancellationToken);

    /// <summary>Reads a complete, previously published drawing without preparing assets or building commands.</summary>
    /// <param name="run">Immutable shaped text.</param>
    /// <param name="drawing">The published commands, or null on a miss.</param>
    /// <param name="physicalScale">Positive finite run-to-pixel scale.</param>
    /// <param name="style">Optional round halo.</param>
    /// <returns>Whether the requested drawing is currently retained.</returns>
    /// <remarks>The returned commands are borrowed. Insert them before the next context operation that
    /// can record or publish drawings, or use <see cref="TryAcquireDrawing"/> to keep them longer.</remarks>
    public bool TryGetDrawing(GlyphRun2D run, [NotNullWhen(true)] out DrawList2D? drawing, float physicalScale = 1, GlyphRunStyle2D? style = null)
    {
        var key = new PreparationKey(run, ValidateRequest(run, physicalScale, style ?? _defaultStyle), physicalScale);
        drawing = _preparedDrawings.GetValueOrDefault(key)?.Content;
        return drawing is not null;
    }

    /// <summary>Retains an already published drawing without requesting work on a cache miss.</summary>
    /// <param name="run">Immutable shaped text.</param>
    /// <param name="lease">The caller-owned lease, or null on a miss.</param>
    /// <param name="physicalScale">Positive finite run-to-pixel scale.</param>
    /// <param name="style">Optional round halo.</param>
    /// <returns>Whether a published drawing could be retained.</returns>
    public bool TryAcquireDrawing(GlyphRun2D run, [NotNullWhen(true)] out TextDrawingLease2D? lease, float physicalScale = 1, GlyphRunStyle2D? style = null)
    {
        lease = TryGetDrawing(run, out DrawList2D? drawing, physicalScale, style) ? new(drawing) : null;
        return lease is not null;
    }

    /// <summary>Prepares and retains a drawing for use across later recordings or cache evictions.</summary>
    /// <param name="run">Immutable shaped text.</param>
    /// <param name="physicalScale">Positive finite run-to-pixel scale.</param>
    /// <param name="style">Optional round halo.</param>
    /// <param name="cancellationToken">Cancels this wait without cancelling shared generation.</param>
    /// <returns>A caller-owned lease on the complete drawing.</returns>
    /// <remarks>Await before another operation on this context.</remarks>
    public async ValueTask<TextDrawingLease2D> AcquireDrawingAsync(GlyphRun2D run, float physicalScale = 1, GlyphRunStyle2D? style = null, CancellationToken cancellationToken = default)
        => new(await GetDrawingAsync(run, physicalScale, style, cancellationToken).ConfigureAwait(false));

    /// <summary>Advances preparation until the requested immutable commands have been published.</summary>
    /// <param name="run">Immutable shaped text.</param>
    /// <param name="physicalScale">Positive finite run-to-pixel scale.</param>
    /// <param name="style">Optional round halo.</param>
    /// <param name="cancellationToken">Cancels this caller's wait, without cancelling shared generation.</param>
    /// <returns>The complete borrowed commands.</returns>
    /// <remarks>Await before another operation on this context. Insert the result before the next recording or
    /// publication. Use <see cref="AcquireDrawingAsync"/> to retain it across context operations.</remarks>
    public async ValueTask<DrawList2D> GetDrawingAsync(GlyphRun2D run, float physicalScale = 1, GlyphRunStyle2D? style = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var key = new PreparationKey(run, ValidateRequest(run, physicalScale, style ?? _defaultStyle), physicalScale);
        while (true)
        {
            if (_preparedDrawings.TryGetValue(key, out PreparedDrawing? published))
            {
                return published.Content;
            }

            EnqueueDrawing(key, null);
            await AdvanceAsync(cancellationToken).ConfigureAwait(false);
            if (_preparedDrawings.TryGetValue(key, out published))
            {
                return published.Content;
            }

            // Drain staged rows or another publication group before waiting.
            if (_generating.Count != 0 && _staged.Count == 0
                && (_pendingDrawings.TryGetValue(key, out PendingDrawing pending)
                    ? HasPendingAssets(pending.Dependencies)
                    : _pendingDrawings.Count == _options.MaxRecordings))
            {
                await WaitForGenerationAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }

    internal void CheckActive() => ObjectDisposedException.ThrowIf(_disposed, this);

    internal TextDrawingAdmission2D RequestDrawing(GlyphRun2D run, float physicalScale, GlyphRunStyle2D? style, HashSet<Publication>? batch)
        => EnqueueDrawing(new PreparationKey(run, ValidateRequest(run, physicalScale, style ?? _defaultStyle), physicalScale), batch);

    internal void Withdraw(HashSet<Publication> batch)
    {
        foreach (Publication request in batch)
        {
            if (!request.Published && --request.Subscribers == 0 && !request.ContextRequested)
            {
                _pendingDrawings.Remove(request.Key);
            }
        }

        batch.Clear();
    }

    internal async ValueTask CompleteRequestsAsync(HashSet<Publication>? batch, CancellationToken cancellationToken)
    {
        CheckActive();
        cancellationToken.ThrowIfCancellationRequested();
        long start = Stopwatch.GetTimestamp();
        while (true)
        {
            batch?.RemoveWhere(static request => request.Published);
            if ((batch?.Count ?? _pendingDrawings.Count) == 0)
            {
                break;
            }

            cancellationToken.ThrowIfCancellationRequested();
            await CollectGenerationsAsync().ConfigureAwait(false);
            if (CanGrowUpload(batch))
            {
                await WaitForGenerationAsync(cancellationToken).ConfigureAwait(false);
                continue;
            }

            await UploadAndPublishAsync(cancellationToken, batch).ConfigureAwait(false);
        }

        _batchTicks += Stopwatch.GetTimestamp() - start;
    }

    private static bool HasPendingAssets(IReadOnlyList<Asset> dependencies)
    {
        for (int i = 0; i < dependencies.Count; i++)
        {
            if (dependencies[i] is { Ready: false, Failed: false })
            {
                return true;
            }
        }

        return false;
    }

    private bool HasBatchDependencies(HashSet<Publication> batch)
    {
        foreach (Publication request in batch)
        {
            if (HasPendingAssets(_pendingDrawings[request.Key].Dependencies))
            {
                return true;
            }
        }

        return false;
    }

    // Only the drain operation may wait to coalesce blocks. AdvanceAsync
    // still submits ready data immediately, within a single frame's budget.
    private bool CanGrowUpload(HashSet<Publication>? batch)
    {
        if (_uploadSubmission is not null || _generating.Count == 0)
        {
            return false;
        }

        // An idle slot with queued work means the CPU budget blocked admission.
        // Free staged pixels before waiting on a potentially unrelated worker.
        if (_staged.Count != 0 && _generationQueue.Count != 0 && _generating.Count < _options.MaxConcurrentGenerations)
        {
            return false;
        }

        int remaining = _options.MaxUploadBytesPerFrame;
        foreach (Asset asset in _staged)
        {
            remaining -= asset.Image!.Pixels.Length;
            if (remaining <= 0 || asset.Cursor != 0)
            {
                return false;
            }
        }

        // An unrelated job queued by GetDrawing must not delay publication.
        foreach ((IReadOnlyList<Asset> dependencies, Publication request) in _pendingDrawings.Values)
        {
            if (batch is not null && !batch.Contains(request))
            {
                continue;
            }

            for (int i = 0; i < dependencies.Count; i++)
            {
                if (dependencies[i] is { Image: null, Failed: false })
                {
                    return true;
                }
            }
        }

        return false;
    }

    private async ValueTask WaitForGenerationAsync(CancellationToken cancellationToken)
    {
        try
        {
            // Refill whichever worker finishes first. The active set is bounded
            // by MaxConcurrentGenerations, independent of atlas residency.
            foreach (Asset asset in _generating)
            {
                _generationWaits.Add(asset.Job!);
            }

            long start = Stopwatch.GetTimestamp();
            await Task.WhenAny(CollectionsMarshal.AsSpan(_generationWaits)).WaitAsync(cancellationToken).ConfigureAwait(false);
            _generationWaitTicks += Stopwatch.GetTimestamp() - start;
        }
        finally
        {
            _generationWaits.Clear();
        }
    }

    private TextDrawingAdmission2D EnqueueDrawing(PreparationKey key, HashSet<Publication>? batch)
    {
        if (_preparedDrawings.ContainsKey(key))
        {
            return TextDrawingAdmission2D.Ready;
        }

        if (_pendingDrawings.TryGetValue(key, out PendingDrawing pending))
        {
            pending.Request.Subscribe(batch);
            return TextDrawingAdmission2D.Queued;
        }

        if (_pendingDrawings.Count >= _options.MaxRecordings)
        {
            return TextDrawingAdmission2D.QueueFull;
        }

        List<Asset>? dependencies = null;
        IReadOnlyList<GlyphPlacement2D> glyphs = key.Run.Glyphs;
        for (int i = 0; i < glyphs.Count; i++)
        {
            if (GetAsset(glyphs[i], key.Run.Paint, key.Style, key.PhysicalScale, true, out _) is { Ready: false, Failed: false } asset)
            {
                dependencies ??= [];
                if (!dependencies.Contains(asset))
                {
                    dependencies.Add(asset);
                }
            }
        }

        var request = new Publication(key);
        _pendingDrawings.Add(key, new(dependencies is null ? Array.Empty<Asset>() : dependencies, request));
        request.Subscribe(batch);
        StartQueued();
        return TextDrawingAdmission2D.Queued;
    }

    private void PublishPreparedDrawings(CancellationToken cancellationToken, HashSet<Publication>? batch)
    {
        if (_pendingDrawings.Count == 0)
        {
            return;
        }

        int remaining = MaxPublicationsPerAdvance;

        // The owner removes published keys only. Dictionary.Remove preserves active
        // enumerators and GetDrawingCore(request: false) cannot enqueue new requests.
        foreach ((IReadOnlyList<Asset> dependencies, Publication request) in _pendingDrawings.Values)
        {
            if (remaining == 0)
            {
                break;
            }

            if ((batch is not null && !batch.Contains(request)) || HasPendingAssets(dependencies))
            {
                continue;
            }

            cancellationToken.ThrowIfCancellationRequested();
            PreparationKey key = request.Key;
            DrawList2D content = GetDrawingCore(key.Run, key.PhysicalScale, key.Style, false);
            if (_preparedDrawings.Count >= _options.MaxRecordings)
            {
                PreparationKey oldest = _publicationOrder.Dequeue();
                _preparedDrawings.Remove(oldest, out PreparedDrawing? evicted);
                evicted?.Lease?.Dispose();
            }

            _preparedDrawings.Add(key, new(content));
            _publicationOrder.Enqueue(key);
            _pendingDrawings.Remove(key);
            request.Published = true;
            remaining--;
        }
    }

    private void RetainPublishedDrawings()
    {
        foreach (PreparedDrawing drawing in _preparedDrawings.Values)
        {
            drawing.Lease ??= DrawingPacketStore2D.Retain([drawing.Content]);
        }
    }

    internal readonly record struct PreparationKey(GlyphRun2D Run, GlyphRunStyle2D Style, float PhysicalScale);

    private readonly record struct PendingDrawing(IReadOnlyList<Asset> Dependencies, Publication Request);

    // Use publication identity rather than the key: an evicted run can be requested again
    // while an older batch that shared its first publication is still alive.
    internal sealed class Publication(PreparationKey key)
    {
        internal PreparationKey Key { get; } = key;

        internal int Subscribers { get; set; }

        internal bool ContextRequested { get; private set; }

        internal bool Published { get; set; }

        internal void Subscribe(HashSet<Publication>? batch)
        {
            if (batch is null)
            {
                ContextRequested = true;
            }
            else if (batch.Add(this))
            {
                Subscribers++;
            }
        }
    }

    private sealed class PreparedDrawing(DrawList2D content)
    {
        internal DrawList2D Content { get; } = content;

        internal IDisposable? Lease { get; set; }
    }
}
