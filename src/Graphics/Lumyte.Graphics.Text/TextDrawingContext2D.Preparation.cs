using System.Diagnostics.CodeAnalysis;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Graphics.Text;

/// <summary>Queues and publishes complete 2D drawings for shaped text.</summary>
public sealed partial class TextDrawingContext2D
{
    private const int MaxPublicationsPerAdvance = 128;
    private static readonly GlyphRunStyle2D _defaultStyle = new();
    private readonly Dictionary<PreparationKey, List<Asset>> _pendingDrawings = [];
    private readonly Dictionary<PreparationKey, PreparedDrawing> _preparedDrawings = [];

    /// <summary>Queues a shaped run and its assets for publication by <see cref="AdvanceAsync"/>.</summary>
    /// <param name="run">Immutable shaped text.</param>
    /// <param name="physicalScale">Positive finite run-to-pixel scale.</param>
    /// <param name="style">Optional round halo.</param>
    /// <remarks>If the preparation queue is full, retry after advancing it. A ready or queued request is reused.</remarks>
    public void Prepare(GlyphRun2D run, float physicalScale = 1, GlyphRunStyle2D? style = null)
    {
        var key = new PreparationKey(run, ValidateRequest(run, physicalScale, style ?? _defaultStyle), physicalScale);
        if (_preparedDrawings.ContainsKey(key) || _pendingDrawings.ContainsKey(key) || _pendingDrawings.Count >= _options.MaxRecordings)
        {
            return;
        }

        var dependencies = new List<Asset>();
        foreach (GlyphPlacement2D glyph in run.Glyphs)
        {
            if (GetAsset(glyph, run.Paint, key.Style, physicalScale, true, out _) is { Ready: false, Failed: false } asset && !dependencies.Contains(asset))
            {
                dependencies.Add(asset);
            }
        }

        _pendingDrawings.Add(key, dependencies);
        StartQueued();
    }

    /// <summary>Reads a complete, previously published drawing without preparing assets or building commands.</summary>
    /// <param name="run">Immutable shaped text.</param>
    /// <param name="drawing">The published commands, or null on a miss.</param>
    /// <param name="physicalScale">Positive finite run-to-pixel scale.</param>
    /// <param name="style">Optional round halo.</param>
    /// <returns>Whether the requested drawing is currently retained.</returns>
    public bool TryGetDrawing(GlyphRun2D run, [NotNullWhen(true)] out DrawList2D? drawing, float physicalScale = 1, GlyphRunStyle2D? style = null)
    {
        var key = new PreparationKey(run, ValidateRequest(run, physicalScale, style ?? _defaultStyle), physicalScale);
        drawing = _preparedDrawings.GetValueOrDefault(key)?.Content;
        return drawing is not null;
    }

    /// <summary>Advances preparation until the requested immutable commands have been published.</summary>
    /// <param name="run">Immutable shaped text.</param>
    /// <param name="physicalScale">Positive finite run-to-pixel scale.</param>
    /// <param name="style">Optional round halo.</param>
    /// <param name="cancellationToken">Cancels this caller's wait, without cancelling shared generation.</param>
    /// <returns>The complete commands.</returns>
    /// <remarks>Await before another operation on this context.</remarks>
    public async ValueTask<DrawList2D> GetDrawingAsync(GlyphRun2D run, float physicalScale = 1, GlyphRunStyle2D? style = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        style = ValidateRequest(run, physicalScale, style ?? _defaultStyle);
        var key = new PreparationKey(run, style, physicalScale);
        while (!TryGetDrawing(run, out DrawList2D? drawing, physicalScale, style))
        {
            Prepare(run, physicalScale, style);
            await AdvanceAsync(cancellationToken).ConfigureAwait(false);
            if (TryGetDrawing(run, out drawing, physicalScale, style))
            {
                return drawing;
            }

            if (!_pendingDrawings.TryGetValue(key, out List<Asset>? dependencies))
            {
                // Preparation may have been refused because the queue was full.
                dependencies = _pendingDrawings.Values.SelectMany(assets => assets).Distinct().ToList();
            }

            if (dependencies.Any(asset => asset.Image is not null && !asset.Ready && !asset.Failed))
            {
                continue;
            }

            Task[] jobs = dependencies.Where(asset => asset.Job is not null).Select(asset => (Task)asset.Job!).ToArray();
            if (jobs.Length == 0 && dependencies.Any(asset => !asset.Ready && !asset.Failed))
            {
                // This request can be behind other ranges occupying the bounded workers.
                jobs = _assets.Values.Where(asset => asset.Job is not null).Select(asset => (Task)asset.Job!).ToArray();
            }

            if (jobs.Length > 0)
            {
                await Task.WhenAny(jobs).WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await Task.Yield();
            }
        }

        return _preparedDrawings[key].Content;
    }

    internal void CheckActive() => ObjectDisposedException.ThrowIf(_disposed, this);

    private void PublishPreparedDrawings(CancellationToken cancellationToken)
    {
        if (_pendingDrawings.Count == 0)
        {
            return;
        }

        int remaining = MaxPublicationsPerAdvance;
        foreach ((PreparationKey key, List<Asset> dependencies) in _pendingDrawings.ToArray())
        {
            if (remaining == 0)
            {
                break;
            }

            if (dependencies.Any(asset => !asset.Ready && !asset.Failed))
            {
                continue;
            }

            cancellationToken.ThrowIfCancellationRequested();
            DrawList2D content = GetDrawingCore(key.Run, key.PhysicalScale, key.Style, false);
            if (_preparedDrawings.Count >= _options.MaxRecordings)
            {
                PreparationKey oldest = _preparedDrawings.Keys.First();
                _preparedDrawings[oldest].Lease?.Dispose();
                _preparedDrawings.Remove(oldest);
            }

            _preparedDrawings.Add(key, new(content));
            _pendingDrawings.Remove(key);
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

    private readonly record struct PreparationKey(GlyphRun2D Run, GlyphRunStyle2D Style, float PhysicalScale);

    private sealed class PreparedDrawing(DrawList2D content)
    {
        internal DrawList2D Content { get; } = content;

        internal IDisposable? Lease { get; set; }
    }
}
