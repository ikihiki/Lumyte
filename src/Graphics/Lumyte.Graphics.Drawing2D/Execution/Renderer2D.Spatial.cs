using System.Numerics;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>Prepares reusable local content and physical screen tiles independently.</summary>
public sealed partial class Renderer2D
{
    private DrawingPreparationQueue2D? _preparationQueue;

    /// <summary>Gets optional physical screen partitioning; null preserves full-target execution.</summary>
    public DrawingTilingOptions2D? Tiling { get; init; }

    /// <summary>Gets the local-analysis and conservative allocation limits.</summary>
    public DrawingPreparationOptions2D PreparationOptions { get; init; } = new();

    /// <summary>Gets reuse selections for confirmed immutable numeric payloads across placements.</summary>
    public long SharedNumericPayloadHits => _resources.NumericReuseHits;

    /// <summary>Gets scheduled numeric uploads replaced by immutable sharing or device copies.</summary>
    public long ReusedNumericUploadBytes => _resources.ReusedNumericUploadBytes;

    private DrawingPreparationQueue2D PreparationQueue => _preparationQueue ??= new(PreparationOptions, AccountSpatialCpuMemory);

    /// <summary>Registers shared local analysis without binding it to a viewport.</summary>
    /// <param name="content">Immutable commands retained by the request.</param>
    /// <param name="profile">Precision and optional indexing hints.</param>
    /// <returns>A request lease that is independent of prepared frame lifetimes.</returns>
    public DrawingPreparationTicket2D RequestPreparation(DrawList2D content, DrawingPreparationProfile2D profile)
    {
        EnterSpatialPreparation();
        try
        {
            PreparationOptions.Validate();
            return PreparationQueue.Request(content, profile);
        }
        finally
        {
            Volatile.Write(ref _preparing, 0);
        }
    }

    /// <summary>Registers existing device-independent analysis without rebuilding its geometry.</summary>
    /// <param name="content">The immutable precomputed content, retained through the request.</param>
    /// <param name="profile">The expected reuse profile; execution still checks each path's precision.</param>
    /// <returns>A shared request lease.</returns>
    public DrawingPreparationTicket2D RequestPreparation(PrecomputedDrawingContent2D content, DrawingPreparationProfile2D profile)
    {
        EnterSpatialPreparation();
        try
        {
            PreparationOptions.Validate();
            return PreparationQueue.Import(content, profile);
        }
        finally
        {
            Volatile.Write(ref _preparing, 0);
        }
    }

    /// <summary>Advances device-free local analysis without uploading or submitting GPU work.</summary>
    /// <param name="cpuBudgetMilliseconds">Positive finite cooperative slice budget.</param>
    /// <param name="cancellationToken">Cancels this call after work reaches a safe checkpoint.</param>
    /// <returns>Immutable queue readiness and reservation statistics.</returns>
    public async ValueTask<DrawingPreparationProgress2D> AdvancePreparationAsync(double cpuBudgetMilliseconds, CancellationToken cancellationToken = default)
    {
        if (!double.IsFinite(cpuBudgetMilliseconds) || cpuBudgetMilliseconds <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(cpuBudgetMilliseconds));
        }

        EnterSpatialPreparation();
        try
        {
            PreparationOptions.Validate();
            await PreparationQueue.AdvanceAsync(cpuBudgetMilliseconds, false, cancellationToken).ConfigureAwait(false);
            return PreparationQueue.Progress;
        }
        finally
        {
            Volatile.Write(ref _preparing, 0);
        }
    }

    /// <summary>Prepares retained content using an independent view and explicit publication budgets.</summary>
    /// <param name="source">Caller-owned immutable scene snapshot, kept alive across this call.</param>
    /// <param name="target">Caller-owned current-frame attachment.</param>
    /// <param name="options">View, exactness and cooperative admission policy.</param>
    /// <param name="cancellationToken">Cancels without publishing a frame.</param>
    /// <returns>A one-shot completion-safe frame, with explicit incomplete-tile diagnostics.</returns>
    public async ValueTask<PreparedDrawingFrame2D> PrepareAsync(DrawingSnapshot2D source, RenderTarget2D target, DrawingFrameOptions2D options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        try
        {
            return await PrepareRetainedAsync(source, target, cancellationToken, options).ConfigureAwait(false);
        }
        catch (DrawingBudgetExceededException2D error) when (options.Availability == DrawingFrameAvailability2D.Progressive)
        {
            int pending = ((IDrawingSceneSource2D)source).Entries.Select(entry => entry.Content).Distinct(ReferenceEqualityComparer.Instance).Count();
            var empty = new SpatialSource(source.Revision, []);
            PreparedDrawingFrame2D frame = await PrepareRetainedAsync(empty, target, cancellationToken).ConfigureAwait(false);
            frame.PreparationProgress = PreparationQueue.Progress with { ReadyGroups = 0, PendingGroups = pending, Error = error.Message };
            frame.TileStatistics = frame.TileStatistics with { CompleteTiles = 0 };
            return frame;
        }
    }

    private void AccountSpatialCpuMemory(Dictionary<object, long> owners)
    {
        _retained.AccountCpuMemory(owners);
        _resources.AccountCpuMemory(owners);
    }

    private void EnterSpatialPreparation()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (Interlocked.CompareExchange(ref _preparing, 1, 0) != 0)
        {
            throw new InvalidOperationException("Concurrent preparation using one Renderer2D is not supported.");
        }
    }

    private async ValueTask<SpatialFrame> PrepareSpatialSourceAsync(IDrawingSceneSource2D source, DrawingFrameOptions2D options, float pixelScale, CancellationToken cancellationToken)
    {
        PreparationOptions.Validate();
        IReadOnlyList<DrawingSceneEntry2D> originals = source.Entries;
        IReadOnlyList<DrawingPreparationQueue2D.Entry> requests = PreparationQueue.Demand(originals.Select(entry => entry.Content), originals.Select(entry => PrecomputedPath2D.MaximumScale(entry.Transform * options.ViewTransform) * pixelScale).ToArray());
        bool complete = options.Availability == DrawingFrameAvailability2D.Complete;
        await PreparationQueue.AdvanceAsync(options.PreparationBudgetMilliseconds, complete, cancellationToken).ConfigureAwait(false);
        var entries = new List<DrawingSceneEntry2D>(originals.Count);
        var unique = new HashSet<DrawingPreparationQueue2D.Entry>();
        int ready = 0, pending = 0, failed = 0;
        string? error = null;
        for (int index = 0; index < originals.Count; index++)
        {
            DrawingPreparationQueue2D.Entry request = requests[index];
            bool admitted = request.Drawing is not null;
            if (unique.Add(request))
            {
                ready += admitted ? 1 : 0;
                failed += request.Error is null ? 0 : 1;
                pending += !admitted && request.Error is null ? 1 : 0;
                error ??= request.Error ?? request.PendingReason;
            }

            if (!admitted)
            {
                continue;
            }

            DrawingSceneEntry2D original = originals[index];
            Matrix3x2 view = options.ViewTransform;
            IReadOnlyList<DrawingSceneClip2D> clips = view == Matrix3x2.Identity ? original.Clips : original.Clips.Select(clip => clip with { Transform = clip.Transform * view }).ToArray();
            entries.Add(original with { Content = request.Drawing!, Transform = original.Transform * view, Clips = clips });
        }

        if (complete && (pending != 0 || failed != 0))
        {
            throw new InvalidOperationException(error ?? "The complete frame does not fit its local preparation reservation.");
        }

        DrawingPreparationProgress2D progress = PreparationQueue.Progress with { ReadyGroups = ready, PendingGroups = pending, FailedGroups = failed, Error = error };
        return new(new(source.Revision, entries), progress);
    }

    private sealed record SpatialFrame(SpatialSource Source, DrawingPreparationProgress2D Progress);

    private sealed record SpatialSource(ulong Revision, IReadOnlyList<DrawingSceneEntry2D> Entries) : IDrawingSceneSource2D;
}
