using System.Diagnostics;
using System.Numerics;
using Lumyte.Graphics.Abstractions;
using PreparedAsset = Lumyte.Graphics.Drawing2D.DrawingPreparationAssetCache2D.Entry;

namespace Lumyte.Graphics.Drawing2D;

// Progressive preparation uses independent immutable group assets. GPU transient targets and
// pipelines are shared; all device access is serialized by awaiting a task's checkpoint.
internal sealed class ProgressiveFillRenderer2D : IDisposable
{
    private readonly IGraphicDevice _device;
    private readonly DrawingTargetInfo2D _target;
    private readonly FillMethodRenderer2D _fill;
    private readonly StrokeMethodRenderer2D _stroke;
    private readonly Dictionary<DrawingPreparationGroup2D.Identity, Slot> _slots = [];
    private readonly double _budgetMilliseconds;
    private readonly int _publicationsPerFrame;
    private readonly DrawingPreparationAssetCache2D _cache;
    private IReadOnlyList<Slot> _order = [];
    private DrawList2D? _source;
    private bool _outputUsed;
    private bool _disposed;
    private string? _error;
    private int _discarded;
    private long _totalUploadBytes;

    internal ProgressiveFillRenderer2D(IGraphicDevice device, DrawingTargetInfo2D target, double preparationMilliseconds = 2, int publicationsPerFrame = 4, long maxResidentBytes = 1024L * 1024 * 1024, long maxCpuResidentBytes = 1024L * 1024 * 1024, int maxCachedAssets = 1024)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(preparationMilliseconds);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(publicationsPerFrame);
        _device = device;
        _target = target;
        _budgetMilliseconds = preparationMilliseconds;
        _publicationsPerFrame = publicationsPerFrame;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxResidentBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxCpuResidentBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxCachedAssets);
        _cache = new(maxCpuResidentBytes, maxResidentBytes, maxCachedAssets);
        _fill = new(device, target, FillMethod2D.GpuScanline);
        try
        {
            _stroke = new(device, target, StrokeRenderingMethod2D.GpuPatches);
        }
        catch
        {
            _fill.Dispose();
            throw;
        }
    }

    internal bool IsComplete => _order.All(slot => slot.Ready is not null && slot.Exact);

    internal int PendingGroups => _order.Count(slot => slot.Ready is null || !slot.Exact);

    internal long CpuResidentBytes => _cache.CpuBytes;

    internal int CachedAssets => _cache.Entries.Count;

    internal long PreparationBuilds { get; private set; }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _cache.ClearAsync().GetAwaiter().GetResult();
        _slots.Clear();
        _order = [];
        _source = null;
        _stroke.Dispose();
        _fill.Dispose();
    }

    internal Task<ProgressiveFillFrame2D> RenderAsync(DrawList2D source, bool capturePixels = false)
        => RenderCoreAsync(source, null, null, new(0, 0, 0, 1), capturePixels);

    internal Task<ProgressiveFillFrame2D> RenderToTargetAsync(DrawList2D source, IGraphicsTextureView view, TextureBarrierDesc barrier, Vector4 clearColor)
        => RenderCoreAsync(source, view, barrier, clearColor, false);

    private static void Bind(Slot slot, PreparedAsset entry)
    {
        slot.Ready = entry;
        slot.Prepared = entry.Request;
        slot.Exact = entry.Request.MatchesVisual(slot.Request);
        slot.Failed = null;
        slot.Published = Stopwatch.GetTimestamp();
    }

    private long ResidentBytes() => _cache.GpuBytes;

    private async Task UpdateAsync(DrawList2D source)
    {
        if (ReferenceEquals(_source, source))
        {
            return;
        }

        IReadOnlyList<DrawingPreparationGroup2D> groups = DrawingPreparationGroup2D.Capture(source);
        var retained = new HashSet<DrawingPreparationGroup2D.Identity>();
        var order = new List<Slot>(groups.Count);
        foreach (DrawingPreparationGroup2D group in groups)
        {
            retained.Add(group.Key);
            if (!_slots.TryGetValue(group.Key, out Slot? slot))
            {
                slot = new(group);
                _slots.Add(group.Key, slot);
            }
            else if (!slot.Request.Matches(group))
            {
                if (slot.Ready is not null && slot.Exact)
                {
                    slot.Requested = Stopwatch.GetTimestamp();
                }

                slot.Request = group;
                slot.Exact = false;
            }

            if (slot.Ready is null || !slot.Exact)
            {
                PreparedAsset? ready = _cache.FindExact(group) ?? slot.Ready ?? _cache.FindFallback(group);
                if (ready is not null)
                {
                    Bind(slot, ready);
                }
            }

            order.Add(slot);
        }

        foreach (DrawingPreparationGroup2D.Identity key in _slots.Keys.ToArray())
        {
            if (!retained.Contains(key))
            {
                // The cache, rather than a display slot, owns both CPU and GPU resources.
                _slots.Remove(key);
            }
        }

        _order = order;
        _source = source;
        await _cache.TrimAsync(Pinned()).ConfigureAwait(false);
    }

    private HashSet<PreparedAsset> Pinned(PreparedAsset? preparing = null)
    {
        var pinned = _order.Where(slot => slot.Ready is not null).Select(slot => slot.Ready!).ToHashSet();
        foreach (PreparedAsset entry in _cache.Entries)
        {
            if (!entry.Ready && _slots.ContainsKey(entry.Request.Key))
            {
                pinned.Add(entry);
            }
        }

        if (preparing is not null)
        {
            pinned.Add(preparing);
        }

        return pinned;
    }

    private async Task<int> AdvanceAsync()
    {
        long started = Stopwatch.GetTimestamp();
        int published = 0;
        bool ran = false;
        while (published < _publicationsPerFrame && (!ran || Stopwatch.GetElapsedTime(started).TotalMilliseconds < _budgetMilliseconds))
        {
            ran = true;
            Slot? next = _order.Where(slot => !slot.Request.Deferred && (slot.Ready is null || !slot.Exact) && (slot.Failed is null || !slot.Failed.Matches(slot.Request)))
                .OrderBy(slot => slot.Ready is not null)
                .ThenBy(slot => slot.Request.Commands.Length > 64 ? 2 : slot.Request.Commands[0].State.PreparationGroup is null ? 0 : 1)
                .ThenBy(slot => Priority(slot.Request)).FirstOrDefault();
            if (next is not null && _cache.FindExact(next.Request) is { } exact)
            {
                Bind(next, exact);
                continue;
            }

            PreparedAsset? work = next is null
                ? _cache.Entries.Where(entry => !entry.Ready).MinBy(entry => entry.LastUse)
                : _cache.FindPending(next.Request);
            if (work is null)
            {
                if (next is null)
                {
                    break;
                }

                var renderer = new FillMethodRenderer2D(_device, _target, FillMethod2D.GpuScanline, shared: _fill, sharedStroke: _stroke);
                work = new(renderer, next.Request);
                if (!await _cache.AddAsync(work, Pinned()).ConfigureAwait(false))
                {
                    // Under pressure, release an obsolete fallback as one paired asset.
                    PreparedAsset? obsolete = next.Ready;
                    if (obsolete is not null && !_order.Any(slot => !ReferenceEquals(slot, next) && ReferenceEquals(slot.Ready, obsolete)))
                    {
                        next.Ready = null;
                        next.Prepared = null;
                        next.Exact = false;
                        await _cache.RemoveAsync(obsolete).ConfigureAwait(false);
                    }

                    if (!await _cache.AddAsync(work, Pinned()).ConfigureAwait(false))
                    {
                        renderer.Dispose();
                        _error = "Paired CPU/GPU drawing cache admission budget exhausted.";
                        break;
                    }
                }

                work.Budget = new();
                work.Budget.BeginSlice(Math.Max(.01, _budgetMilliseconds - Stopwatch.GetElapsedTime(started).TotalMilliseconds));
                work.Operation = renderer.PrepareIncrementalAsync(work.Request.Drawing, work.Budget);
                PreparationBuilds++;
            }
            else
            {
                work.Budget!.BeginSlice(Math.Max(.01, _budgetMilliseconds - Stopwatch.GetElapsedTime(started).TotalMilliseconds));
            }

            await Task.WhenAny(work.Operation!, work.Budget.Yielded).ConfigureAwait(false);
            work.Refresh();
            if (!await _cache.TrimAsync(Pinned(work)).ConfigureAwait(false))
            {
                if (next is not null)
                {
                    next.Failed = work.Request;
                }

                await _cache.RemoveAsync(work).ConfigureAwait(false);
                _error = "Paired CPU/GPU drawing cache preparation budget exhausted.";
                _discarded++;
                break;
            }

            if (!work.Operation!.IsCompleted)
            {
                break;
            }

            try
            {
                await work.Operation.ConfigureAwait(false);
                work.Ready = true;
                work.Budget.Dispose();
                work.Budget = null;
                work.Operation = null;
                _cache.Touch(work);
                foreach (Slot slot in _order)
                {
                    if ((slot.Request.Key.Equals(work.Request.Key) || work.Request.SharesContent(slot.Request))
                        && (slot.Ready is null || !slot.Exact))
                    {
                        Bind(slot, work);
                    }
                }

                published++;
            }
            catch (Exception error)
            {
                _error = error.Message;
                if (next is not null)
                {
                    next.Failed = work.Request;
                }

                await _cache.RemoveAsync(work).ConfigureAwait(false);
                _discarded++;
            }
        }

        return published;
    }

    private float Priority(DrawingPreparationGroup2D group)
    {
        Vector2 at = group.Placement.Translation * _target.PixelScale;
        return Vector2.DistanceSquared(at, new(_target.Description.Width / 2f, _target.Description.Height / 2f));
    }

    private async Task<ProgressiveFillFrame2D> RenderCoreAsync(DrawList2D source, IGraphicsTextureView? borrowed, TextureBarrierDesc? attachmentBarrier, Vector4 clearColor, bool capturePixels)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        long started = Stopwatch.GetTimestamp();
        await UpdateAsync(source).ConfigureAwait(false);
        double planning = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        long preparing = Stopwatch.GetTimestamp();
        int published = await AdvanceAsync().ConfigureAwait(false);
        double preparation = Stopwatch.GetElapsedTime(preparing).TotalMilliseconds;
        long recording = Stopwatch.GetTimestamp();
        using IGraphicsCommandBuffer commands = _device.CreateCommandBuffer(new());
        IGraphicsTextureView view = borrowed ?? _fill.ProgressiveOutputView;
        var color = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorRead | ResourceAccess.ColorWrite);
        var copy = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyRead);
        commands.Barrier(attachmentBarrier ?? new TextureBarrierDesc { Texture = _fill.ProgressiveOutput, Range = new(0, 1, 0, 1), BeforeState = _outputUsed ? TextureState.CopySource : TextureState.Undefined, AfterState = TextureState.ColorAttachment, Before = _outputUsed ? copy : default, After = color });
        IRenderEncoder clear = commands.BeginRenderPass(new() { ColorAttachments = [new() { View = view, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store, ClearValue = new(clearColor.X, clearColor.Y, clearColor.Z, clearColor.W) }] });
        clear.End();
        var rendered = new List<FillMethodRenderer2D>();
        int visible = 0, current = 0, fallback = 0;
        long upload = 0;
        foreach (Slot slot in _order)
        {
            if (slot.Ready is null)
            {
                continue;
            }

            Matrix3x2 presentation = Matrix3x2.Identity;
            bool exact = slot.Exact;
            if (!exact)
            {
                DrawingPreparationGroup2D prepared = slot.Prepared!;
                if (!prepared.CanReproject)
                {
                    continue;
                }

                Matrix3x2 pixel = Matrix3x2.CreateScale(_target.PixelScale) * Matrix3x2.CreateTranslation(-_target.PixelOrigin);
                bool sameSlot = prepared.Key.Equals(slot.Request.Key);
                Matrix3x2 preparedPlacement = sameSlot ? prepared.Placement : prepared.ContentPlacement;
                Matrix3x2 requestedPlacement = sameSlot ? slot.Request.Placement : slot.Request.ContentPlacement;
                if (!Matrix3x2.Invert(preparedPlacement * pixel, out Matrix3x2 inverse))
                {
                    continue;
                }

                presentation = inverse * requestedPlacement * pixel;
            }

            ScissorRect? clip = exact ? null : PresentationClip(slot.Request);
            if (clip is { Width: 0 } or { Height: 0 })
            {
                // A retained tile can be entirely outside the target while its new
                // content is deferred. Empty scissors are not valid render state.
                continue;
            }

            upload += slot.Ready.Renderer.PendingUploadBytes;
            await slot.Ready.Renderer.RecordPreparedAsync(commands, view, presentation, clip).ConfigureAwait(false);
            _cache.Touch(slot.Ready);
            rendered.Add(slot.Ready.Renderer);
            if (exact)
            {
                current++;
            }
            else
            {
                fallback++;
            }

            visible++;
        }

        if (borrowed is null)
        {
            commands.Barrier(new TextureBarrierDesc { Texture = _fill.ProgressiveOutput, Range = new(0, 1, 0, 1), BeforeState = TextureState.ColorAttachment, AfterState = TextureState.CopySource, Before = color, After = copy });
            if (capturePixels)
            {
                commands.CopyTextureToBuffer(new() { Texture = _fill.ProgressiveOutput, Width = _target.Description.Width, Height = _target.Description.Height }, new() { Buffer = _fill.ProgressiveReadback.SliceElements(0, _fill.ProgressiveReadback.Count), BytesPerRow = _fill.ProgressivePitch, RowsPerImage = _target.Description.Height });
            }
        }

        commands.Finish();
        double record = Stopwatch.GetElapsedTime(recording).TotalMilliseconds;
        long submitting = Stopwatch.GetTimestamp();
        using (IGraphicsSubmission submission = _device.Queue.Submit([commands]))
        {
            await submission.WaitAsync().ConfigureAwait(false);
            commands.Dispose();
            foreach (FillMethodRenderer2D renderer in rendered)
            {
                renderer.CompletePreparedFrame(submission);
            }
        }

        double submit = Stopwatch.GetElapsedTime(submitting).TotalMilliseconds;
        _totalUploadBytes += upload;
        foreach (PreparedAsset entry in _order.Select(slot => slot.Ready).Where(entry => entry is not null).Cast<PreparedAsset>().Distinct())
        {
            entry.Refresh();
        }

        await _cache.TrimAsync(Pinned()).ConfigureAwait(false);
        _outputUsed |= borrowed is null;
        double frame = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        byte[] pixels = [];
        if (capturePixels)
        {
            await _fill.ProgressiveReadback.MapAsync().ConfigureAwait(false);
            byte[] padded = new byte[_fill.ProgressiveReadback.Count];
            _fill.ProgressiveReadback.CopyTo(padded);
            _fill.ProgressiveReadback.Unmap();
            pixels = new byte[_target.Description.Width * _target.Description.Height * 4];
            for (int y = 0; y < _target.Description.Height; y++)
            {
                padded.AsSpan((int)(y * _fill.ProgressivePitch), (int)_target.Description.Width * 4).CopyTo(pixels.AsSpan(y * (int)_target.Description.Width * 4));
            }
        }

        double age = _order.Where(slot => slot.Ready is null || !slot.Exact).Select(slot => Stopwatch.GetElapsedTime(slot.Requested).TotalMilliseconds).DefaultIfEmpty(0).Max();
        return new(pixels, planning, preparation, record, submit, frame, _order.Count, visible, current, fallback, published, PendingGroups, _discarded, upload, ResidentBytes(), age, IsComplete, _error, _order.Count(slot => slot.Request.Deferred), _order.Count(slot => slot.Failed is not null), CpuResidentBytes, CachedAssets, _cache.Entries.Count(entry => !entry.Ready), _cache.Reuses, _cache.Evictions, PreparationBuilds, _totalUploadBytes);
    }

    private ScissorRect? PresentationClip(DrawingPreparationGroup2D request)
    {
        DrawingState2D state = request.Commands[0].State;
        Matrix3x2 pixels = Matrix3x2.CreateScale(_target.PixelScale) * Matrix3x2.CreateTranslation(-_target.PixelOrigin);
        NormalizedClip2D clip = new ClipNormalizationCache2D(_target).Get(state.Clip, pixels, state.Clip.Elements);
        if (clip.Kind is NormalizedClipKind2D.None or NormalizedClipKind2D.SampleMask)
        {
            return null;
        }

        Vector4 box = clip.Samples * .25f;
        int x = Math.Clamp((int)MathF.Floor(box.X), 0, (int)_target.Description.Width);
        int y = Math.Clamp((int)MathF.Floor(box.Y), 0, (int)_target.Description.Height);
        int right = Math.Clamp((int)MathF.Ceiling(box.Z), x, (int)_target.Description.Width);
        int bottom = Math.Clamp((int)MathF.Ceiling(box.W), y, (int)_target.Description.Height);
        return new((uint)x, (uint)y, (uint)(right - x), (uint)(bottom - y));
    }

    private sealed class Slot(DrawingPreparationGroup2D request)
    {
        internal DrawingPreparationGroup2D Request { get; set; } = request;

        internal DrawingPreparationGroup2D? Prepared { get; set; }

        internal DrawingPreparationGroup2D? Failed { get; set; }

        internal PreparedAsset? Ready { get; set; }

        internal bool Exact { get; set; }

        internal long Requested { get; set; } = Stopwatch.GetTimestamp();

        internal long Published { get; set; }
    }
}
