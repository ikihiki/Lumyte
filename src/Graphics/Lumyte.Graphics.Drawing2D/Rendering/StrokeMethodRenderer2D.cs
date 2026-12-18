using System.Collections.Concurrent;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;
using Lumyte.Mathematics.Colors;
using Microsoft.Extensions.ObjectPool;

namespace Lumyte.Graphics.Drawing2D;

// Experimental comparison backend. All methods consume ordinary StrokePath commands.
// The scene path can preserve page-local coverage. Presentation and clipping still run in painter order.
internal sealed class StrokeMethodRenderer2D : IDisposable
{
    private const int AtlasLogical = 2048;
    private const int MaximumPages = 4096;
    private const int PlacementGuard = 64;
    private static readonly ObjectPool<PreparationWorkspace> _workspaces = new DefaultObjectPool<PreparationWorkspace>(new WorkspacePolicy(), 4);
    private readonly IGraphicDevice _device;
    private readonly bool _comparePathContents;
    private readonly DrawingTargetInfo2D _target;
    private readonly StrokeRenderingMethod2D _method;
    private readonly bool _partition;
    private readonly bool _retainPlacements;
    private readonly bool _allRegions;
    private readonly bool _tuning;
    private readonly List<IDisposable> _owned = [];
    private readonly Renderer2D _common;
    private readonly Dictionary<int, CommonScene> _commonScenes = [];
    private readonly HashSet<int> _commonSceneKeys = [];
    private readonly IGraphicsPipeline _maskPipeline;
    private readonly IGraphicsPipeline _resolvePipeline;
    private readonly IGraphicsPipeline? _stripPipeline;
    private readonly IGraphicsSampler _sampler;
    private readonly IGraphicsComputePipeline? _computePipeline;
    private readonly List<Geometry> _geometry = [];
    private readonly StrokeShapeCache2D? _shapeCache;
    private readonly bool _ownsShapeCache;
    private readonly bool _sceneCoverage;
    private readonly bool _retainGeometry;
    private readonly List<Vector4> _stripOutput = [];
    private readonly List<StripJob> _stripJobs = [];
    private readonly ConcurrentBag<StrokeStripWorkspace2D> _stripWorkspaces = new();
    private readonly DrawingCaptureTarget2D _capture;
    private readonly Scratch _scratch;
    private bool _outputUsed;
    private long _geometryBytes;
    private int _primitiveCount;
    private int _workspaceCount;
    private StrokePathCommand2D[] _strokeScratch = [];
    private Buffer? _geometryBuffer;
    private Frame? _frame;
    private bool _placedFrame;
    private (DrawingState2D State, PaintGraph2D Paint)[] _placedStates = [];

    internal StrokeMethodRenderer2D(IGraphicDevice device, DrawingTargetInfo2D target, StrokeRenderingMethod2D method, bool partition = true, bool retainPlacements = true, bool? allRegions = null, bool tuning = true, bool comparePathContents = false, StrokeShapeCache2D? shapeCache = null, bool retainGeometry = true, StrokeMethodRenderer2D? shared = null, bool prepareSceneCoverage = false)
    {
        (_device, _target, _method) = (device, target, method);
        _comparePathContents = comparePathContents;
        _shapeCache = retainGeometry ? shapeCache ?? new StrokeShapeCache2D(8 * 1024 * 1024) : null;
        _ownsShapeCache = shapeCache is null;
        _retainGeometry = retainGeometry;
        _partition = partition;
        _tuning = tuning;
        _sceneCoverage = method == StrokeRenderingMethod2D.GpuPatches && (shared?._sceneCoverage ?? prepareSceneCoverage);
        _retainPlacements = retainPlacements && partition && method != StrokeRenderingMethod2D.SparseStrips;
        _allRegions = (allRegions ?? (method != StrokeRenderingMethod2D.ComputeTiles)) && _retainPlacements && (method != StrokeRenderingMethod2D.ComputeTiles || tuning);
        try
        {
            _common = Own(new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault()));
            if (shared is not null)
            {
                if (shared._method != method || shared._target != target)
                {
                    throw new ArgumentException("Shared stroke resources require matching targets and methods.", nameof(shared));
                }

                _maskPipeline = shared._maskPipeline;
                _resolvePipeline = shared._resolvePipeline;
                _stripPipeline = shared._stripPipeline;
                _sampler = shared._sampler;
                _computePipeline = shared._computePipeline;
                _capture = shared._capture;
                _scratch = Own(new Scratch(device, method, shared._scratch));
                return;
            }

            _maskPipeline = Pipeline(method == StrokeRenderingMethod2D.GpuPatches ? "stroke-patch-vertex" : "stroke-cpu-vertex", "stroke-white-fragment");
            _resolvePipeline = method == StrokeRenderingMethod2D.ComputeTiles
                ? Pipeline("stroke-compute-resolve-vertex", "stroke-compute-resolve-fragment")
                : Pipeline("stroke-resolve-vertex", "stroke-resolve-fragment");
            if (method == StrokeRenderingMethod2D.ComputeTiles)
            {
                IGraphicsShader compute = Own(device.CreateShader(DrawingShaders2D.Get("stroke-compute")));
                _computePipeline = Own(device.CreateComputePipeline(new() { ComputeShader = compute }));
            }

            if (method == StrokeRenderingMethod2D.SparseStrips)
            {
                _stripPipeline = Pipeline("stroke-strips-vertex", "stroke-strips-fragment");
            }

            _sampler = Own(device.CreateSampler(new() { MinFilter = tuning ? FilterMode.Linear : FilterMode.Nearest, MagFilter = tuning ? FilterMode.Linear : FilterMode.Nearest, MipmapFilter = FilterMode.Nearest, AddressU = AddressMode.ClampToEdge, AddressV = AddressMode.ClampToEdge }));
            _capture = Own(new DrawingCaptureTarget2D(device, target.Description));
            _scratch = Own(new Scratch(device, method));
        }
        catch
        {
            for (int index = _owned.Count - 1; index >= 0; index--)
            {
                _owned[index].Dispose();
            }

            throw;
        }
    }

    internal double LastPrepareMilliseconds { get; private set; }

    internal StrokePreparationProfile2D LastPreparation { get; private set; } = new(0, 0, 0, 0, 0, false);

    internal double LastCommonPrepareMilliseconds { get; private set; }

    internal long LastUploadBytes { get; private set; }

    internal long PendingUploadBytes => (_geometryBuffer?.PendingBytes ?? 0) + (_frame?.Data?.PendingBytes ?? 0);

    internal int LastUncachedShapeBuilds { get; private set; }

    internal int LastUncachedRegionBuilds { get; private set; }

    internal long ResidentBytes => checked((_geometryBuffer?.Bytes ?? 0) + _scratch.Bytes);

    internal long PreparedCpuBytes => 512L + _geometryBytes + (_geometry.Capacity * 128L)
        + (_stripOutput.Capacity * 16L) + (_strokeScratch.LongLength * 8) + (_placedStates.LongLength * 48)
        + (_ownsShapeCache ? _shapeCache?.Bytes ?? 0 : 0)
        + (_frame is { } frame ? (frame.StatesData.LongLength * 16)
            + (frame.Colors.LongLength * 16) + (frame.Anchors.LongLength * 8) + (frame.Slots.Capacity * 192L)
            + (frame.Pages.Capacity * 384L) + (frame.Source.Count * 1024L) : 0);

    internal bool RetainsAllRegions => _allRegions;

    internal int ShapeCount => _geometry.Count;

    internal int PrimitiveCount => _primitiveCount;

    internal int StripCount => _frame?.StripCount ?? 0;

    internal int AtlasPages => _method == StrokeRenderingMethod2D.ComputeTiles ? _frame?.Pages.Count ?? 0 : _frame?.Pages.Count(page => page.Visible && page.Atlas is not null) ?? 0;

    internal int StrokeMaskHits { get; private set; }

    internal int StrokeMaskPasses { get; private set; }

    internal long CachedStrokeBytes => _frame?.Pages.Sum(page => page.Cache?.Bytes ?? 0) ?? 0;

    internal long ReservedStrokeBytes => _frame?.Pages.Where(page => page.Cache is not null).Sum(page => page.CacheBytes) ?? 0;

    internal long RequestedStrokeBytes => _frame?.Pages.Where(page => page.Visible).Sum(page => page.CacheBytes) ?? 0;

    public void Dispose()
    {
        _frame?.Dispose();
        if (_ownsShapeCache)
        {
            _shapeCache?.Clear();
        }

        foreach (CommonScene scene in _commonScenes.Values)
        {
            scene.Scene.Dispose();
        }

        _commonScenes.Clear();
        _scratch.InvalidateBindings();
        _geometryBuffer?.Dispose();
        _stripOutput.Clear();
        _stripOutput.TrimExcess();
        _stripJobs.Clear();
        _stripJobs.TrimExcess();
        _stripWorkspaces.Clear();
        for (int index = _owned.Count - 1; index >= 0; index--)
        {
            _owned[index].Dispose();
        }
    }

    // The scene owns an immutable prepared frame. Its per-presentation camera and
    // viewport scissor affect only the resolve, never the page-local mask.
    internal void EnableSceneCoverage(Func<long, IDisposable?> reserve)
    {
        if (!_sceneCoverage || _frame is not { } frame)
        {
            return;
        }

        foreach (Page page in frame.Pages)
        {
            if (page.Visible && page.Cache is null && page.CacheWidth != 0 && page.CacheHeight != 0 && reserve(page.CacheBytes) is { } budget)
            {
                page.Cache = new(_device, frame.Data!.Device, _sampler, page.CacheWidth, page.CacheHeight, budget);
            }
        }
    }

    internal async Task<bool> TryPreparePlacementsAsync(IReadOnlyList<DrawingCommandPlacement2D> placements)
    {
        LastUncachedShapeBuilds = LastUncachedRegionBuilds = 0;
        long started = Stopwatch.GetTimestamp();
        Frame? frame = _frame;
        if (!_allRegions || frame is null || placements.Count != _geometry.Count || frame.Parts.Any(part => part.Common is not null))
        {
            return false;
        }

        Matrix3x2 pixels = Matrix3x2.CreateScale(_target.PixelScale) * Matrix3x2.CreateTranslation(-_target.PixelOrigin);
        if (_placedStates.Length != placements.Count)
        {
            _placedStates = new (DrawingState2D, PaintGraph2D)[placements.Count];
        }

        // Validate the complete sequence before changing the currently drawable frame.
        for (int index = 0; index < placements.Count; index++)
        {
            DrawingCommandPlacement2D placement = placements[index];
            if (placement.Command is not StrokePathCommand2D stroke || stroke.Paint.Root is not SolidPaintNode2D)
            {
                return false;
            }

            float width = stroke.Style.Width;
            if (stroke.Style.MetricSpace == StrokeMetricSpace2D.ContentParent)
            {
                Matrix3x2 local = stroke.State.Transform * placement.ToParent;
                double a = ((double)local.M11 * local.M11) + ((double)local.M12 * local.M12);
                double b = ((double)local.M21 * local.M21) + ((double)local.M22 * local.M22);
                double dot = ((double)local.M11 * local.M21) + ((double)local.M12 * local.M22);
                if (!(a > 0 && Math.Abs(a - b) <= a * 0.000001 && Math.Abs(dot) <= a * 0.000001))
                {
                    return false;
                }

                width = (float)(width / Math.Sqrt(a));
            }

            Matrix3x2 linear = placement.State.Transform * pixels;
            linear.Translation = Vector2.Zero;
            Geometry geometry = _geometry[index];
            StrokeStyle2D old = geometry.Style;
            if (geometry.Linear != linear || old.Width != width || old.Cap != stroke.Style.Cap || old.Join != stroke.Style.Join || old.MiterLimit != stroke.Style.MiterLimit
                || (!ReferenceEquals(geometry.Path, stroke.Path) && !(_comparePathContents && geometry.Path.Segments.SequenceEqual(stroke.Path.Segments))))
            {
                return false;
            }

            _placedStates[index] = (placement.State, stroke.Paint);
        }

        long validated = Stopwatch.GetTimestamp();
        frame.Dispose();
        var clips = new ClipNormalizationCache2D(_target);
        for (int index = 0; index < _placedStates.Length; index++)
        {
            (DrawingState2D state, PaintGraph2D paint) = _placedStates[index];
            UpdateShapeState(frame, index, state, paint, pixels, clips);
        }

        UpdatePageVisibility(frame);
        long layoutReady = Stopwatch.GetTimestamp();
        await frame.Data!.UpdateAsync(frame.StatesData, CancellationToken.None, destinationOffset: frame.DynamicOffset).ConfigureAwait(false);
        _placedFrame = true;
        LastUploadBytes = frame.Data.TransferBytes;
        LastPreparation = new(Stopwatch.GetElapsedTime(started, validated).TotalMilliseconds, Stopwatch.GetElapsedTime(validated, layoutReady).TotalMilliseconds, 0, Stopwatch.GetElapsedTime(layoutReady).TotalMilliseconds, 0, true);
        LastPrepareMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        return true;
    }

    internal async Task PrepareAsync(DrawList2D source, CancellationToken cancellationToken = default, DrawingPreparationBudget2D? preparationBudget = null)
    {
        long started = Stopwatch.GetTimestamp();
        LastUploadBytes = 0;
        if (_ownsShapeCache)
        {
            _shapeCache?.BeginFrame();
        }

        LastUncachedShapeBuilds = LastUncachedRegionBuilds = 0;
        LastPreparation = new(0, 0, 0, 0, 0, false);
        if (!_placedFrame && ReferenceEquals(_frame?.Source, source))
        {
            LastPrepareMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            return;
        }

        using var lease = new PreparationLease(this);
        PreparationWorkspace workspace = lease.Workspace;
        _placedFrame = false;
        Frame? previous = _frame;
        _frame = null;
        previous?.Dispose();
        StrokePathCommand2D[] strokes = _tuning ? GetStrokes(source) : source.Commands.OfType<StrokePathCommand2D>().ToArray();
        Matrix3x2 pixels = Matrix3x2.CreateScale(_target.PixelScale) * Matrix3x2.CreateTranslation(-_target.PixelOrigin);
        bool reuseCachedShapes = false;
        bool rebuild = strokes.Length != _geometry.Count;
        for (int index = 0; index < strokes.Length && !rebuild; index++)
        {
            Matrix3x2 linear = strokes[index].State.Transform * pixels;
            linear.Translation = Vector2.Zero;
            Geometry old = _geometry[index];
            bool samePath = ReferenceEquals(old.Path, strokes[index].Path) || (_comparePathContents && old.Path.Segments.SequenceEqual(strokes[index].Path.Segments));
            rebuild = !samePath || old.Style != strokes[index].Style || old.Linear != linear;
        }

        if (rebuild)
        {
            _shapeCache?.Clear();
            if (_shapeCache is not null)
            {
                bool analytic = _method == StrokeRenderingMethod2D.GpuPatches;
                bool indexed = _partition && _method != StrokeRenderingMethod2D.SparseStrips;
                foreach (Geometry geometry in _geometry)
                {
                    _shapeCache.Remember(geometry.Path, geometry.Style, geometry.Linear, analytic, indexed, geometry.Data, geometry.Regions);
                }

                int sampled = 0, matches = 0;
                int step = Math.Max(1, strokes.Length / 32);
                for (int index = 0; index < strokes.Length; index += step)
                {
                    StrokePathCommand2D stroke = strokes[index];
                    sampled++;
                    if (_shapeCache.Contains(stroke.Path, stroke.Style, stroke.State.Transform * pixels, analytic, indexed))
                    {
                        matches++;
                    }
                }

                reuseCachedShapes = sampled != 0 && matches * 2 >= sampled;
                if (!reuseCachedShapes)
                {
                    _shapeCache.Clear();
                }
            }

            _geometry.Clear();
            _geometryBytes = 0;
            _primitiveCount = 0;
            List<Vector4> packed = workspace.Upload;
            for (int index = 0; index < strokes.Length; index++)
            {
                if (preparationBudget is not null)
                {
                    await preparationBudget.CheckpointAsync().ConfigureAwait(false);
                }

                StrokePathCommand2D stroke = strokes[index];
                if (stroke.Paint.Root is not SolidPaintNode2D)
                {
                    throw new NotSupportedException("The comparison backend requires solid stroke paint.");
                }

                Matrix3x2 linear = stroke.State.Transform * pixels;
                linear.Translation = Vector2.Zero;
                bool analytic = _method == StrokeRenderingMethod2D.GpuPatches;
                bool indexed = _partition && _method != StrokeRenderingMethod2D.SparseStrips;
                StrokeShapeCache2D.Shape? retained = reuseCachedShapes ? _shapeCache?.Get(stroke.Path, stroke.Style, linear, analytic, indexed, stroke.State.Precomputation) : null;
                Vector4[] data = retained?.Data ?? StrokeGeometry2D.Build(stroke.Path, stroke.Style, linear, analytic, stroke.State.Precomputation, scratch: workspace.Shape);
                if (retained is null)
                {
                    LastUncachedShapeBuilds++;
                    LastUncachedRegionBuilds += indexed ? 1 : 0;
                }

                int divisions = Divisions(stroke.Style, linear);
                StrokeRegionIndex2D.Region[] bins = retained?.Regions ?? (indexed ? StrokeRegionIndex2D.Build(data, linear, analytic) : []);
                Vector4[] bounds = _tuning && _method == StrokeRenderingMethod2D.ComputeTiles ? PrimitiveBounds(data, linear) : [];
                _geometry.Add(new(stroke.Path, stroke.Style, linear, data, _primitiveCount, data.Length / 3, divisions, bins, bounds));
                _geometryBytes += (data.LongLength + bounds.LongLength) * 16;
                foreach (StrokeRegionIndex2D.Region bin in bins)
                {
                    _geometryBytes += 64L + (bin.Primitives.LongLength * 4);
                }

                _primitiveCount += data.Length / 3;
                if (_method != StrokeRenderingMethod2D.SparseStrips)
                {
                    PackShape(packed, data, index, divisions, analytic, _tuning);
                }
            }

            _shapeCache?.Clear();
            if (_tuning && _method == StrokeRenderingMethod2D.GpuPatches)
            {
                Dictionary<int, int> circles = workspace.Circles;
                for (int primitive = 0; primitive < _primitiveCount; primitive++)
                {
                    int headerIndex = (primitive * 4) + 3;
                    Vector4 header = packed[headerIndex];
                    if (BitConverter.SingleToUInt32Bits(header.Z) != 0)
                    {
                        continue;
                    }

                    int divisions = (int)BitConverter.SingleToUInt32Bits(header.Y);
                    if (!circles.TryGetValue(divisions, out int first))
                    {
                        first = packed.Count;
                        circles.Add(divisions, first);
                        for (int point = 0; point <= divisions; point++)
                        {
                            float angle = (2 * MathF.PI * point) / divisions;
                            packed.Add(new(MathF.Cos(angle), MathF.Sin(angle), 0, 0));
                        }
                    }

                    header.W = BitConverter.UInt32BitsToSingle((uint)(first + 1));
                    packed[headerIndex] = header;
                }
            }

            if (_method != StrokeRenderingMethod2D.SparseStrips)
            {
                if (!_retainGeometry || _geometryBuffer is null || _geometryBuffer.Device.Count < (ulong)Math.Max(1, packed.Count))
                {
                    _scratch.InvalidateBindings();
                    _geometryBuffer?.Dispose();
                    _geometryBuffer = null;
                    _geometryBuffer = await Buffer.CreateAsync(_device, packed, cancellationToken, capacity: _retainGeometry ? checked(packed.Count + (packed.Count / 4)) : 0).ConfigureAwait(false);
                }
                else
                {
                    await _geometryBuffer.UpdateListAsync(packed, cancellationToken).ConfigureAwait(false);
                }

                LastUploadBytes += _geometryBuffer.TransferBytes;
            }
        }

        long geometryReady = Stopwatch.GetTimestamp();
        if (!rebuild && _retainPlacements && previous is not null && previous.CanReuse(source, strokes, pixels))
        {
            long validated = Stopwatch.GetTimestamp();
            await UpdatePlacementsAsync(previous, source, strokes, pixels, cancellationToken).ConfigureAwait(false);
            _frame = previous;
            LastPrepareMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            LastPreparation = LastPreparation with { GeometryMilliseconds = Stopwatch.GetElapsedTime(started, validated).TotalMilliseconds, ReusedLayout = true };
            return;
        }

        var frame = new Frame(_device, source, _scratch)
        {
            AllRegions = _allRegions,
            Anchors = _retainPlacements && !_allRegions ? new Vector2[strokes.Length] : [],
        };
        for (int index = 0; index < frame.Anchors.Length; index++)
        {
            frame.Anchors[index] = (strokes[index].State.Transform * pixels).Translation;
        }

        // The geometry upload has copied the active span. Reuse its backing
        // storage for descriptors, keeping only placement states for later pans.
        List<Vector4> metadata = workspace.Upload;
        metadata.Clear();
        List<Vector4> strips = _tuning ? _stripOutput : [];
        strips.Clear();
        List<StripJob> stripJobs = _stripJobs;
        if (stripJobs.Count > strokes.Length)
        {
            stripJobs.RemoveRange(strokes.Length, stripJobs.Count - strokes.Length);
        }

        List<(Geometry Geometry, int[]? Primitives)> regions = workspace.Regions;
        int regionCount = 0;
        var pendingCommon = new List<DrawingCommand2D>();
        int pendingFirst = 0;
        Page? page = null;
        int shape = 0;
        var clips = new ClipNormalizationCache2D(_target);
        for (int commandIndex = 0; commandIndex < source.Commands.Count; commandIndex++)
        {
            if (preparationBudget is not null)
            {
                await preparationBudget.CheckpointAsync().ConfigureAwait(false);
            }

            DrawingCommand2D command = source.Commands[commandIndex];
            cancellationToken.ThrowIfCancellationRequested();
            if (command is not StrokePathCommand2D stroke)
            {
                if (page is not null)
                {
                    page.Count = regionCount - page.First;
                    page = null;
                }

                if (pendingCommon.Count == 0)
                {
                    pendingFirst = commandIndex;
                }

                pendingCommon.Add(command);
                continue;
            }

            if (pendingCommon.Count != 0)
            {
                frame.Parts.Add(new(new DrawList2D(pendingCommon.ToArray()), null, pendingFirst, pendingCommon.Count));
                pendingCommon.Clear();
            }

            NormalizedClip2D clip = clips.Get(stroke.State.Clip, Matrix3x2.Identity, stroke.State.Clip.Elements);
            if (clip.Kind == NormalizedClipKind2D.SampleMask)
            {
                throw new NotSupportedException("The comparison backend currently requires rectangular stroke clips.");
            }

            ScissorRect bounds = DrawingBounds2D.GetScissor(stroke, null, _target, null, false, false, clip.Bounds);
            Matrix3x2 transform = stroke.State.Transform * pixels;
            Vector4 color = DrawingProgram2D.Linear(((SolidPaintNode2D)stroke.Paint.Root).Color);
            Geometry geometry = _geometry[shape];
            if (_method == StrokeRenderingMethod2D.SparseStrips)
            {
                page ??= new(regionCount) { FirstStrip = strips.Count / 2 };
                if (!frame.Pages.Contains(page))
                {
                    frame.Pages.Add(page);
                    frame.Parts.Add(new(null, page));
                }

                if (_tuning)
                {
                    if (shape == stripJobs.Count)
                    {
                        stripJobs.Add(new(geometry.Data, transform, bounds, clip, color, page));
                    }
                    else
                    {
                        StripJob job = stripJobs[shape];
                        job.Data = geometry.Data;
                        job.Transform = transform;
                        job.Bounds = bounds;
                        job.Clip = clip;
                        job.Color = color;
                        job.Page = page;
                        job.Output.Clear();
                    }
                }
                else
                {
                    EmitStrips(geometry.Data, transform, bounds, clip, color, strips);
                }

                page.StripCount = (strips.Count / 2) - page.FirstStrip;
                regionCount++;
            }
            else if (_retainPlacements)
            {
                int dx = (int)MathF.Floor(transform.M31), dy = (int)MathF.Floor(transform.M32);
                foreach (StrokeRegionIndex2D.Region region in geometry.Regions)
                {
                    Vector4 local = region.Bounds;
                    float x = local.X + dx, y = local.Y + dy;
                    if (_allRegions || (x + local.Z > -PlacementGuard && y + local.W > -PlacementGuard && x < _target.Description.Width + PlacementGuard && y < _target.Description.Height + PlacementGuard))
                    {
                        AddRegion(new(0, 0, (uint)local.Z, (uint)local.W), region.Primitives, local);
                    }
                }
            }
            else if (bounds.Width != 0 && bounds.Height != 0)
            {
                if (_partition)
                {
                    int dx = (int)MathF.Floor(transform.M31), dy = (int)MathF.Floor(transform.M32);
                    foreach (StrokeRegionIndex2D.Region region in geometry.Regions)
                    {
                        int x = Math.Max((int)bounds.X, region.X + dx), y = Math.Max((int)bounds.Y, region.Y + dy);
                        int right = Math.Min((int)bounds.X + (int)bounds.Width, region.X + dx + region.Size);
                        int bottom = Math.Min((int)bounds.Y + (int)bounds.Height, region.Y + dy + region.Size);
                        if (right > x && bottom > y)
                        {
                            AddRegion(new((uint)x, (uint)y, (uint)(right - x), (uint)(bottom - y)), region.Primitives);
                        }
                    }
                }
                else
                {
                    AddRegion(bounds, null);
                }
            }

            void AddRegion(ScissorRect regionBounds, int[]? primitives, Vector4? localBounds = null)
            {
                if (regionBounds.Width > AtlasLogical || regionBounds.Height > AtlasLogical)
                {
                    throw new NotSupportedException("A stroke region exceeds the comparison atlas.");
                }

                int atlasX = 0, atlasY = 0;
                if (page is null || !page.TryPlace(regionBounds, out atlasX, out atlasY))
                {
                    if (page is not null)
                    {
                        page.Count = regionCount - page.First;
                    }

                    if (frame.Pages.Count == MaximumPages)
                    {
                        throw new NotSupportedException("Stroke coverage exceeds the comparison pass limit.");
                    }

                    page = new(regionCount);
                    frame.Pages.Add(page);
                    frame.Parts.Add(new(null, page));
                    _ = page.TryPlace(regionBounds, out atlasX, out atlasY);
                }

                metadata.Add(new(transform.M11, transform.M21, transform.M31, 0));
                metadata.Add(new(transform.M12, transform.M22, transform.M32, 0));
                if (localBounds is Vector4 local)
                {
                    metadata.Add(new(local.X + MathF.Floor(transform.M31), local.Y + MathF.Floor(transform.M32), local.Z, local.W));
                    frame.Slots.Add(new(shape, local));
                }
                else
                {
                    metadata.Add(new(regionBounds.X, regionBounds.Y, regionBounds.Width, regionBounds.Height));
                }

                bool clipSamples = _retainPlacements ? clip.Kind != NormalizedClipKind2D.None : clip.Kind == NormalizedClipKind2D.Analytic;
                metadata.Add(new(atlasX, atlasY, clipSamples ? 1 : 0, 0));
                metadata.Add(color);
                metadata.Add(Bits(0, 0, _tuning ? 1u : 0u, 0));
                metadata.Add(clip.Samples * 0.25f);
                regions.Add((geometry, primitives));
                regionCount++;
            }

            shape++;
        }

        if (page is not null)
        {
            page.Count = regionCount - page.First;
        }

        if (pendingCommon.Count != 0)
        {
            frame.Parts.Add(new(new DrawList2D(pendingCommon.ToArray()), null, pendingFirst, pendingCommon.Count));
        }

        long layoutReady = Stopwatch.GetTimestamp();
        long descriptorsReady = layoutReady;
        if (_method == StrokeRenderingMethod2D.SparseStrips)
        {
            if (_tuning)
            {
                Parallel.For<StrokeStripWorkspace2D>(
                    0,
                    stripJobs.Count,
                    new ParallelOptions { CancellationToken = cancellationToken, MaxDegreeOfParallelism = Math.Min(8, Environment.ProcessorCount) },
                    RentStripWorkspace,
                    (index, _, workspace) =>
                    {
                        StripJob job = stripJobs[index];
                        StrokeStripRasterizer2D.Emit(job.Data, job.Transform, job.Bounds, job.Clip, job.Color, job.Output, workspace);
                        return workspace;
                    },
                    ReturnStripWorkspace);
                foreach (StripJob job in stripJobs)
                {
                    if (job.Page.StripCount == 0)
                    {
                        job.Page.FirstStrip = strips.Count / 2;
                    }

                    strips.AddRange(job.Output);
                    job.Page.StripCount += job.Output.Count / 2;
                }

                layoutReady = Stopwatch.GetTimestamp();
                descriptorsReady = layoutReady;
            }

            frame.Data = await _scratch.UpdateAsync(_device, strips, cancellationToken).ConfigureAwait(false);
            frame.StripCount = strips.Count / 2;
        }
        else
        {
            foreach (Page atlas in frame.Pages)
            {
                if (_method == StrokeRenderingMethod2D.ComputeTiles)
                {
                    SortedDictionary<int, List<Vector4>> tasks = workspace.Groups;
                    for (int index = atlas.First; index < atlas.First + atlas.Count; index++)
                    {
                        Vector4 bounds = metadata[(index * 7) + 2];
                        (Geometry geometry, int[]? primitives) = regions[index];
                        int count = primitives?.Length ?? geometry.Count;
                        if (!_tuning)
                        {
                            metadata[(index * 7) + 5] = Bits((uint)metadata.Count, (uint)count, 0, 0);
                            for (int primitive = 0; primitive < count; primitive++)
                            {
                                metadata.Add(Bits((uint)(geometry.First + (primitives?[primitive] ?? primitive)), 0, 0, 0));
                            }
                        }

                        for (uint y = 0; y < bounds.W; y += 16)
                        {
                            for (uint x = 0; x < bounds.Z; x += 16)
                            {
                                int descriptor = 0, candidates = count;
                                if (_tuning)
                                {
                                    int first = metadata.Count;
                                    float tx = bounds.X + x - metadata[index * 7].Z, ty = bounds.Y + y - metadata[(index * 7) + 1].Z;
                                    for (int candidate = 0; candidate < count; candidate++)
                                    {
                                        int primitive = primitives?[candidate] ?? candidate;
                                        Vector4 box = geometry.PrimitiveBounds[primitive];
                                        if (box.X <= tx + 16 && box.Y <= ty + 16 && box.Z >= tx && box.W >= ty)
                                        {
                                            metadata.Add(Bits((uint)(geometry.First + primitive), 0, 0, 0));
                                        }
                                    }

                                    candidates = metadata.Count - first;
                                    descriptor = metadata.Count;
                                    metadata.Add(Bits((uint)first, (uint)candidates, 0, 0));
                                }

                                int bucket = 64;
                                while (bucket < candidates)
                                {
                                    bucket *= 2;
                                }

                                if (!tasks.TryGetValue(bucket, out List<Vector4>? descriptors))
                                {
                                    tasks.Add(bucket, descriptors = []);
                                }

                                descriptors.Add(Bits((uint)index, x, y, (uint)descriptor));
                            }
                        }
                    }

                    foreach ((int bucket, List<Vector4> descriptors) in tasks)
                    {
                        if (descriptors.Count != 0)
                        {
                            atlas.Groups.Add(new(bucket, metadata.Count, descriptors.Count));
                            metadata.AddRange(descriptors);
                            descriptors.Clear();
                        }
                    }

                    continue;
                }

                SortedDictionary<int, List<Vector4>> groups = workspace.Groups;
                for (int index = atlas.First; index < atlas.First + atlas.Count; index++)
                {
                    (Geometry geometry, int[]? primitives) = regions[index];
                    int count = primitives?.Length ?? geometry.Count;
                    for (int candidate = 0; candidate < count; candidate++)
                    {
                        if (preparationBudget is not null && (candidate & 255) == 0)
                        {
                            await preparationBudget.CheckpointAsync().ConfigureAwait(false);
                        }

                        int primitive = primitives?[candidate] ?? candidate;
                        uint kind = _method == StrokeRenderingMethod2D.GpuPatches ? (uint)geometry.Data[(primitive * 3) + 2].W : 2u;
                        int vertices = kind == 0 ? geometry.Divisions * 3 : kind == 1 ? 6 : 3;
                        if (!groups.TryGetValue(vertices, out List<Vector4>? indices))
                        {
                            groups.Add(vertices, indices = []);
                        }

                        indices.Add(Bits((uint)(geometry.First + primitive), (uint)index, 0, 0));
                    }
                }

                foreach ((int vertices, List<Vector4> indices) in groups)
                {
                    if (indices.Count != 0)
                    {
                        atlas.Groups.Add(new(vertices, metadata.Count, indices.Count));
                        metadata.AddRange(indices);
                        indices.Clear();
                    }
                }
            }

            if (_retainPlacements)
            {
                frame.DynamicOffset = metadata.Count;
                for (int index = 0; index < frame.Slots.Count; index++)
                {
                    Slot slot = frame.Slots[index];
                    metadata[(index * 7) + 2] = slot.Bounds;
                    Vector4 atlas = metadata[(index * 7) + 3];
                    atlas.Z = 1;
                    atlas.W = BitConverter.UInt32BitsToSingle((uint)(frame.DynamicOffset + (slot.Shape * 4) + 1));
                    metadata[(index * 7) + 3] = atlas;
                }

                UpdateShapeStates(frame, strokes, pixels, cancellationToken);
                if (_sceneCoverage)
                {
                    foreach (Page atlas in frame.Pages)
                    {
                        atlas.PackCache(frame, metadata);
                    }
                }

                metadata.AddRange(frame.StatesData);
            }

            descriptorsReady = Stopwatch.GetTimestamp();
            frame.Data = await _scratch.UpdateAsync(_device, metadata, cancellationToken).ConfigureAwait(false);
        }

        long uploadReady = Stopwatch.GetTimestamp();
        LastUploadBytes += frame.Data.TransferBytes;
        foreach (Page atlas in frame.Pages)
        {
            await frame.InitializePageAsync(atlas, _method, _geometryBuffer, _sampler, cancellationToken).ConfigureAwait(false);
        }

        _frame = frame;
        LastPrepareMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        LastPreparation = new(Stopwatch.GetElapsedTime(started, geometryReady).TotalMilliseconds, Stopwatch.GetElapsedTime(geometryReady, layoutReady).TotalMilliseconds, Stopwatch.GetElapsedTime(layoutReady, descriptorsReady).TotalMilliseconds, Stopwatch.GetElapsedTime(descriptorsReady, uploadReady).TotalMilliseconds, Stopwatch.GetElapsedTime(uploadReady).TotalMilliseconds, false);
    }

    internal async Task RecordAsync(IGraphicsCommandBuffer commands, IGraphicsTextureView target, CancellationToken cancellationToken = default, Matrix3x2? presentation = null, ScissorRect? presentationClip = null)
    {
        if (presentationClip is { Width: 0 } or { Height: 0 })
        {
            return;
        }

        StrokeMaskHits = StrokeMaskPasses = 0;
        LastCommonPrepareMilliseconds = 0;
        Frame frame = _frame ?? throw new InvalidOperationException("Prepare a frame before recording.");
        _commonSceneKeys.Clear();
        foreach (Part part in frame.Parts)
        {
            if (part.Common is not null)
            {
                _commonSceneKeys.Add(part.FirstCommand);
            }
        }

        foreach (int key in _commonScenes.Keys.ToArray())
        {
            if (!_commonSceneKeys.Contains(key))
            {
                _commonScenes[key].Scene.Dispose();
                _commonScenes.Remove(key);
            }
        }

        _geometryBuffer?.Record(commands);
        frame.Data!.Record(commands);
        foreach (Part part in frame.Parts)
        {
            if (part.Common is not null)
            {
                long commonStarted = Stopwatch.GetTimestamp();
                if (!_commonScenes.TryGetValue(part.FirstCommand, out CommonScene? scene))
                {
                    scene = new(part.Common);
                    _commonScenes.Add(part.FirstCommand, scene);
                }
                else if (!ReferenceEquals(scene.Content, part.Common) && !scene.Content.Commands.SequenceEqual(part.Common.Commands))
                {
                    scene.Scene.ReplaceContent(scene.Node, part.Common);
                    scene.Content = part.Common;
                }

                using DrawingSceneReadLease2D source = scene.Scene.Borrow();
                PreparedDrawingFrame2D common = await _common.PrepareAsync(source, new() { View = target, PixelScale = _target.PixelScale, LoadOp = AttachmentLoadOp.Load }).ConfigureAwait(false);
                LastCommonPrepareMilliseconds += Stopwatch.GetElapsedTime(commonStarted).TotalMilliseconds;
                frame.RetainedPending.Add(common);
                common.Record(commands);
                continue;
            }

            RecordPage(commands, target, frame, part.Page!, presentation, presentationClip);
        }
    }

    internal void RecordPatches(IGraphicsCommandBuffer commands, IGraphicsTextureView target)
    {
        Frame frame = _frame ?? throw new InvalidOperationException("Prepare the stroke batch before recording.");
        _geometryBuffer?.Record(commands);
        frame.Data!.Record(commands);
        foreach (Part part in frame.Parts)
        {
            RecordPage(commands, target, frame, part.Page!, Matrix3x2.Identity, null);
        }
    }

    internal void CompleteFrame(IGraphicsSubmission submission)
    {
        if (_frame is { } frame)
        {
            foreach (IDisposable pending in frame.Pending)
            {
                pending.Dispose();
            }

            frame.Pending.Clear();
            foreach (PreparedDrawingFrame2D pending in frame.RetainedPending)
            {
                pending.AttachSubmission(submission);
                pending.Retire();
            }

            frame.RetainedPending.Clear();
        }
    }

    internal void CompleteSceneFrame()
    {
        if (_frame is not { } frame)
        {
            return;
        }

        if (frame.RetainedPending.Count != 0)
        {
            throw new InvalidOperationException("Scene scanline commands must use standard components for non-stroke common drawing.");
        }

        foreach (IDisposable pending in frame.Pending)
        {
            pending.Dispose();
        }

        frame.Pending.Clear();
        foreach (Page page in frame.Pages)
        {
            if (page.Cache is { Recorded: true } cache)
            {
                cache.Ready = true;
                cache.Recorded = false;
            }
        }
    }

    internal async Task<StrokeMethodFrameResult2D> RenderFrameAsync(DrawList2D source, CancellationToken cancellationToken = default, bool capturePixels = true)
    {
        long started = Stopwatch.GetTimestamp();
        await PrepareAsync(source, cancellationToken).ConfigureAwait(false);
        long recordStarted = Stopwatch.GetTimestamp();
        using IGraphicsCommandBuffer commands = _device.CreateCommandBuffer(new());
        var copy = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyRead);
        var color = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorRead | ResourceAccess.ColorWrite);
        commands.Barrier(new TextureBarrierDesc { Texture = _capture.Output, Range = new(0, 1, 0, 1), Before = _outputUsed ? copy : default, After = color, BeforeState = _outputUsed ? TextureState.CopySource : TextureState.Undefined, AfterState = TextureState.ColorAttachment });
        IRenderEncoder clear = commands.BeginRenderPass(new() { Label = "drawing2d.stroke-resolve", ColorAttachments = [new() { View = _capture.View, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store, ClearValue = new(0, 0, 0, 1) }] });
        clear.End();
        await RecordAsync(commands, _capture.View, cancellationToken).ConfigureAwait(false);
        commands.Barrier(new TextureBarrierDesc { Texture = _capture.Output, Range = new(0, 1, 0, 1), Before = color, After = copy, BeforeState = TextureState.ColorAttachment, AfterState = TextureState.CopySource });
        if (capturePixels)
        {
            commands.CopyTextureToBuffer(new() { Texture = _capture.Output, Width = _target.Description.Width, Height = _target.Description.Height }, new() { Buffer = _capture.Readback.SliceElements(0, _capture.Readback.Count), BytesPerRow = _capture.Pitch, RowsPerImage = _target.Description.Height });
        }

        commands.Finish();
        double recordMilliseconds = Stopwatch.GetElapsedTime(recordStarted).TotalMilliseconds;
        long submitStarted = Stopwatch.GetTimestamp();
        double submitWaitMilliseconds;
        using (IGraphicsSubmission submission = _device.Queue.Submit([commands]))
        {
            await submission.WaitAsync().ConfigureAwait(false);
            submitWaitMilliseconds = Stopwatch.GetElapsedTime(submitStarted).TotalMilliseconds;
            commands.Dispose();
            CompleteFrame(submission);
        }

        _outputUsed = true;
        double recordSubmitWait = Stopwatch.GetElapsedTime(recordStarted).TotalMilliseconds;
        double wall = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        if (!capturePixels)
        {
            long cleanup = Stopwatch.GetTimestamp();
            wall += Stopwatch.GetElapsedTime(cleanup).TotalMilliseconds;
            return new([], LastPrepareMilliseconds, recordSubmitWait, wall, 0, LastUploadBytes, ResidentBytes, ShapeCount, PrimitiveCount, StripCount, AtlasPages, LastPreparation, LastCommonPrepareMilliseconds, recordMilliseconds, submitWaitMilliseconds);
        }

        long readStarted = Stopwatch.GetTimestamp();
        await _capture.Readback.MapAsync(cancellationToken).ConfigureAwait(false);
        byte[] padded = new byte[_capture.Readback.Count];
        _capture.Readback.CopyTo(padded);
        _capture.Readback.Unmap();
        byte[] pixels = new byte[_target.Description.Width * _target.Description.Height * 4];
        for (int row = 0; row < _target.Description.Height; row++)
        {
            padded.AsSpan((int)(row * _capture.Pitch), (int)_target.Description.Width * 4).CopyTo(pixels.AsSpan(row * (int)_target.Description.Width * 4));
        }

        double readMilliseconds = Stopwatch.GetElapsedTime(readStarted).TotalMilliseconds;
        long cleanupStarted = Stopwatch.GetTimestamp();
        wall += Stopwatch.GetElapsedTime(cleanupStarted).TotalMilliseconds;
        return new(pixels, LastPrepareMilliseconds, recordSubmitWait, wall, readMilliseconds, LastUploadBytes, ResidentBytes, ShapeCount, PrimitiveCount, StripCount, AtlasPages, LastPreparation, LastCommonPrepareMilliseconds, recordMilliseconds, submitWaitMilliseconds);
    }

    private static void EmitStrips(Vector4[] triangles, Matrix3x2 transform, ScissorRect bounds, NormalizedClip2D clip, Vector4 color, List<Vector4> output)
    {
        if (bounds.Width == 0 || bounds.Height == 0)
        {
            return;
        }

        var rows = new Dictionary<int, List<(int Start, int End)>>();
        for (int index = 0; index < triangles.Length; index += 3)
        {
            var a = Vector2.Transform(new(triangles[index].X, triangles[index].Y), transform);
            var b = Vector2.Transform(new(triangles[index + 1].X, triangles[index + 1].Y), transform);
            var c = Vector2.Transform(new(triangles[index + 2].X, triangles[index + 2].Y), transform);
            int firstY = Math.Max((int)bounds.Y * 4, (int)Math.Ceiling((Math.Min(a.Y, Math.Min(b.Y, c.Y)) * 4) - 0.5));
            int lastY = Math.Min(((int)(bounds.Y + bounds.Height) * 4) - 1, (int)Math.Floor((Math.Max(a.Y, Math.Max(b.Y, c.Y)) * 4) - 0.5));
            for (int y = firstY; y <= lastY; y++)
            {
                double sampleY = (y + 0.5) / 4;
                if (clip.Kind == NormalizedClipKind2D.Analytic && (sampleY < clip.Samples.Y * 0.25 || sampleY >= clip.Samples.W * 0.25))
                {
                    continue;
                }

                double low = double.PositiveInfinity, high = double.NegativeInfinity;
                Edge(a, b);
                Edge(b, c);
                Edge(c, a);
                if (!double.IsFinite(low))
                {
                    continue;
                }

                if (clip.Kind == NormalizedClipKind2D.Analytic)
                {
                    low = Math.Max(low, clip.Samples.X * 0.25);
                    high = Math.Min(high, Math.BitDecrement(clip.Samples.Z * 0.25));
                }

                int start = Math.Max((int)bounds.X * 4, (int)Math.Ceiling((low * 4) - 0.5));
                int end = Math.Min(((int)(bounds.X + bounds.Width) * 4) - 1, (int)Math.Floor((high * 4) - 0.5));
                if (start <= end)
                {
                    if (!rows.TryGetValue(y, out List<(int Start, int End)>? intervals))
                    {
                        rows.Add(y, intervals = []);
                    }

                    intervals.Add((start, end));
                }

                void Edge(Vector2 p, Vector2 q)
                {
                    if ((p.Y <= sampleY && q.Y > sampleY) || (q.Y <= sampleY && p.Y > sampleY))
                    {
                        double x = p.X + ((sampleY - p.Y) * ((double)q.X - p.X) / ((double)q.Y - p.Y));
                        low = Math.Min(low, x);
                        high = Math.Max(high, x);
                    }
                }
            }
        }

        uint[] coverage = new uint[bounds.Width];
        for (int y = (int)bounds.Y; y < bounds.Y + bounds.Height; y++)
        {
            Array.Clear(coverage);
            for (int sy = 0; sy < 4; sy++)
            {
                if (!rows.TryGetValue((y * 4) + sy, out List<(int Start, int End)>? intervals))
                {
                    continue;
                }

                intervals.Sort((left, right) => left.Start.CompareTo(right.Start));
                int start = -1, end = -1;
                foreach ((int from, int to) in intervals)
                {
                    if (start < 0 || from > end + 1)
                    {
                        Flush();
                        start = from;
                    }

                    end = Math.Max(end, to);
                }

                Flush();
                void Flush()
                {
                    if (start < 0)
                    {
                        return;
                    }

                    for (int x = start / 4; x <= end / 4; x++)
                    {
                        int first = Math.Max(start, x * 4) % 4, last = Math.Min(end, (x * 4) + 3) % 4;
                        uint bits = ((1u << (last - first + 1)) - 1) << (first + (sy * 4));
                        coverage[x - bounds.X] |= bits;
                    }
                }
            }

            int run = 0;
            while (run < coverage.Length)
            {
                int length = 1;
                int hits = BitOperations.PopCount(coverage[run]);
                while (run + length < coverage.Length && BitOperations.PopCount(coverage[run + length]) == hits)
                {
                    length++;
                }

                if (hits != 0)
                {
                    output.Add(new(bounds.X + run, y, length, hits / 16f));
                    output.Add(color);
                }

                run += length;
            }
        }
    }

    private static void PackShape(List<Vector4> packed, Vector4[] data, int index, int divisions, bool analytic, bool tuning)
    {
        if (tuning && !analytic)
        {
            packed.AddRange(data);
            return;
        }

        for (int offset = 0; offset < data.Length; offset += 3)
        {
            Vector4 endpoints = data[offset];
            Vector4 segment = data[offset + 1];
            uint kind = analytic ? (uint)data[offset + 2].W : 2u;
            if (tuning && kind == 1)
            {
                Vector2 delta = new(endpoints.Z - endpoints.X, endpoints.W - endpoints.Y);
                float lengthSquared = delta.LengthSquared();
                if (lengthSquared > 0 && float.IsFinite(lengthSquared))
                {
                    Vector2 normal = Vector2.Normalize(new(-delta.Y, delta.X)) * segment.X;
                    segment.Y = normal.X;
                    segment.Z = normal.Y;
                    segment.W = 1;
                }
            }

            packed.Add(endpoints);
            packed.Add(segment);
            packed.Add(data[offset + 2]);
            packed.Add(Bits((uint)index, (uint)divisions, kind, 0));
        }
    }

    private static Vector4[] PrimitiveBounds(Vector4[] triangles, Matrix3x2 linear)
    {
        var result = new Vector4[triangles.Length / 3];
        for (int index = 0; index < result.Length; index++)
        {
            Vector4 a = triangles[index * 3], b = triangles[(index * 3) + 1], c = triangles[(index * 3) + 2];
            Vector2 pa = Vector2.Transform(new(a.X, a.Y), linear), pb = Vector2.Transform(new(b.X, b.Y), linear), pc = Vector2.Transform(new(c.X, c.Y), linear);
            Vector2 lo = Vector2.Min(pa, Vector2.Min(pb, pc)) - new Vector2(2), hi = Vector2.Max(pa, Vector2.Max(pb, pc)) + new Vector2(2);
            result[index] = new(lo, hi.X, hi.Y);
        }

        return result;
    }

    private static void SetState(IRenderEncoder encoder, IGraphicsPipeline pipeline, uint width, uint height, bool union, bool blend = true)
    {
        encoder.SetPipeline(pipeline);
        encoder.SetRenderState(new()
        {
            Rasterization = new() { Cull = CullMode.None },
            ColorTargets = [new() { BlendEnable = blend, Color = new() { Source = BlendFactor.One, Destination = union ? BlendFactor.One : BlendFactor.OneMinusSourceAlpha, Operation = union ? BlendOperation.Max : BlendOperation.Add }, Alpha = new() { Source = BlendFactor.One, Destination = union ? BlendFactor.One : BlendFactor.OneMinusSourceAlpha, Operation = union ? BlendOperation.Max : BlendOperation.Add } }],
        });
        encoder.SetViewport(new(0, 0, width, height, 0, 1));
        encoder.SetScissor(new(0, 0, width, height));
        encoder.SetBlendConstant(new(0, 0, 0, 0));
        encoder.SetStencilReference(0);
    }

    private static int Divisions(StrokeStyle2D style, Matrix3x2 transform)
    {
        double scale = Math.Sqrt(((double)transform.M11 * transform.M11) + ((double)transform.M12 * transform.M12) + ((double)transform.M21 * transform.M21) + ((double)transform.M22 * transform.M22));
        double required = Math.Ceiling(Math.PI / Math.Acos(Math.Clamp(1 - (0.125 / Math.Max(style.Width * 0.5 * scale, 0.125)), -1, 1)));
        return checked((int)Math.Clamp(required, 8, 4096));
    }

    private static void UpdatePageVisibility(Frame frame)
    {
        if (frame.AllRegions)
        {
            foreach (Page page in frame.Pages)
            {
                page.Visible = false;
                for (int index = page.First; index < page.First + page.Count; index++)
                {
                    Slot slot = frame.Slots[index];
                    int first = slot.Shape * 4;
                    float x = slot.Bounds.X + MathF.Floor(frame.StatesData[first].Z), y = slot.Bounds.Y + MathF.Floor(frame.StatesData[first + 1].Z);
                    Vector4 clip = frame.StatesData[first + 3];
                    if (MathF.Min(x + slot.Bounds.Z, clip.Z) > MathF.Max(x, clip.X) && MathF.Min(y + slot.Bounds.W, clip.W) > MathF.Max(y, clip.Y))
                    {
                        page.Visible = true;
                        break;
                    }
                }
            }
        }
    }

    private static Vector4 Bits(uint a, uint b, uint c, uint d) => new(BitConverter.UInt32BitsToSingle(a), BitConverter.UInt32BitsToSingle(b), BitConverter.UInt32BitsToSingle(c), BitConverter.UInt32BitsToSingle(d));

    private void RecordPage(IGraphicsCommandBuffer commands, IGraphicsTextureView target, Frame frame, Page page, Matrix3x2? presentation, ScissorRect? presentationClip)
    {
        if (!page.Visible)
        {
            return;
        }

        if (_method == StrokeRenderingMethod2D.ComputeTiles)
        {
            IGraphicsBuffer<uint> coverage = frame.Coverage!;
            var read = new BarrierScope(PipelineStage.FragmentShader, ResourceAccess.ShaderRead);
            var write = new BarrierScope(PipelineStage.ComputeShader, ResourceAccess.ShaderWrite);
            commands.Barrier(new BufferBarrierDesc<uint> { Buffer = coverage.SliceElements(0, coverage.Count), Before = frame.AtlasUsed ? read : default, After = write });

            IComputeEncoder compute = commands.BeginComputePass(new() { Label = "drawing2d.stroke-compute" });
            try
            {
                compute.SetPipeline(_computePipeline!);
                foreach (Group group in page.Groups)
                {
                    var arguments = new StrokeComputeArguments2D(page.GeometryRef!, page.MaskFrameRef!, page.ComputeCoverageRef!, (uint)group.First, (uint)group.Count, (uint)group.Vertices, _tuning ? 1u : 0u);
                    page.MaskResources!.Dispatch(compute, in arguments, Math.Min(65535u, (uint)group.Count), ((uint)group.Count + 65534) / 65535);
                }
            }
            finally
            {
                compute.End();
            }

            commands.Barrier(new BufferBarrierDesc<uint> { Buffer = coverage.SliceElements(0, coverage.Count), Before = write, After = read });
            frame.AtlasUsed = true;
        }
        else if (page.Cache is { Ready: true })
        {
            StrokeMaskHits++;
        }
        else if (_method != StrokeRenderingMethod2D.SparseStrips)
        {
            StrokeMaskPasses++;
            var read = new BarrierScope(PipelineStage.FragmentShader, ResourceAccess.ShaderRead);
            var write = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorWrite);
            commands.Barrier(new TextureBarrierDesc { Texture = page.Atlas!, Range = new(0, 1, 0, 1), Before = frame.AtlasUsed ? read : default, After = write, BeforeState = frame.AtlasUsed ? TextureState.Sampled : TextureState.Undefined, AfterState = TextureState.ColorAttachment });
            IRenderEncoder mask = commands.BeginRenderPass(new() { Label = "drawing2d.stroke-mask", ColorAttachments = [new() { View = page.View!, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store }] });
            SetState(mask, _maskPipeline, AtlasLogical * 4, AtlasLogical * 4, true);
            foreach (Group group in page.Groups)
            {
                var arguments = new StrokeMethodArguments2D(page.GeometryRef!, page.MaskFrameRef!, new(AtlasLogical * 4), (uint)group.First);
                page.MaskResources!.Draw(mask, in arguments, (uint)group.Vertices, (uint)group.Count);
            }

            mask.End();
            commands.Barrier(new TextureBarrierDesc { Texture = page.Atlas!, Range = new(0, 1, 0, 1), Before = write, After = read, BeforeState = TextureState.ColorAttachment, AfterState = TextureState.Sampled });
            page.Cache?.Capture(commands, page, _resolvePipeline, write, read);
            frame.AtlasUsed = true;
        }

        IRenderEncoder render = commands.BeginRenderPass(new() { Label = "drawing2d.stroke-resolve", ColorAttachments = [new() { View = target, LoadOp = AttachmentLoadOp.Load, StoreOp = AttachmentStoreOp.Store }] });
        SetState(render, _method == StrokeRenderingMethod2D.SparseStrips ? _stripPipeline! : _resolvePipeline, _target.Description.Width, _target.Description.Height, false);
        if (presentationClip is { } clip)
        {
            render.SetScissor(clip);
        }

        if (_method == StrokeRenderingMethod2D.SparseStrips && page.StripCount != 0)
        {
            var arguments = new StrokeStripArguments2D(page.FrameRef!, new(_target.Description.Width, _target.Description.Height), _tuning ? 1u : 0u, (uint)page.FirstStrip);
            page.Resources!.Draw(render, in arguments, 6, (uint)page.StripCount);
        }
        else if (_method == StrokeRenderingMethod2D.ComputeTiles)
        {
            var arguments = new StrokeComputeResolveArguments2D(page.FrameRef!, page.CoverageRef!, new(_target.Description.Width, _target.Description.Height), (uint)page.First, presentation);
            page.Resources!.Draw(render, in arguments, 6, (uint)page.Count);
        }
        else if (_method != StrokeRenderingMethod2D.SparseStrips)
        {
            CachedMask? cache = page.Cache;
            var arguments = new StrokeResolveArguments2D(cache?.FrameRef ?? page.FrameRef!, cache?.AtlasRef ?? page.AtlasRef!, cache?.SamplerRef ?? page.SamplerRef!, new(_target.Description.Width, _target.Description.Height), cache?.Size ?? new Vector2(AtlasLogical * 4), (uint)page.First, presentation, cache is null ? 0u : 2u);
            (cache?.Resources ?? page.Resources!).Draw(render, in arguments, 6, (uint)page.Count);
        }

        render.End();
    }

    private StrokePathCommand2D[] GetStrokes(DrawList2D source)
    {
        int count = 0;
        foreach (DrawingCommand2D command in source.Commands)
        {
            if (command is StrokePathCommand2D stroke)
            {
                if (count == _strokeScratch.Length)
                {
                    Array.Resize(ref _strokeScratch, Math.Max(4, _strokeScratch.Length * 2));
                }

                _strokeScratch[count++] = stroke;
            }
        }

        if (count != _strokeScratch.Length)
        {
            Array.Resize(ref _strokeScratch, count);
        }

        return _strokeScratch;
    }

    private StrokeStripWorkspace2D RentStripWorkspace()
    {
        if (_stripWorkspaces.TryTake(out StrokeStripWorkspace2D? workspace))
        {
            Interlocked.Decrement(ref _workspaceCount);
            return workspace;
        }

        return new();
    }

    private void ReturnStripWorkspace(StrokeStripWorkspace2D workspace)
    {
        if (Interlocked.Increment(ref _workspaceCount) <= 8)
        {
            _stripWorkspaces.Add(workspace);
        }
        else
        {
            Interlocked.Decrement(ref _workspaceCount);
        }
    }

    private void UpdateShapeStates(Frame frame, StrokePathCommand2D[] strokes, Matrix3x2 pixels, CancellationToken cancellationToken)
    {
        if (frame.StatesData.Length != strokes.Length * 4)
        {
            frame.StatesData = new Vector4[strokes.Length * 4];
            frame.Colors = new SRgba<float>[strokes.Length];
        }

        var clips = new ClipNormalizationCache2D(_target);
        for (int index = 0; index < strokes.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            StrokePathCommand2D stroke = strokes[index];
            UpdateShapeState(frame, index, stroke.State, stroke.Paint, pixels, clips);
        }

        UpdatePageVisibility(frame);
    }

    private void UpdateShapeState(Frame frame, int index, DrawingState2D state, PaintGraph2D graph, Matrix3x2 pixels, ClipNormalizationCache2D clips)
    {
        NormalizedClip2D clip = clips.Get(state.Clip, Matrix3x2.Identity, state.Clip.Elements);
        if (clip.Kind == NormalizedClipKind2D.SampleMask || graph.Root is not SolidPaintNode2D paint)
        {
            throw new NotSupportedException("Retained comparison placements require solid paint and rectangular clips.");
        }

        Matrix3x2 transform = state.Transform * pixels;
        int first = index * 4;
        frame.StatesData[first] = new(transform.M11, transform.M21, transform.M31, 0);
        frame.StatesData[first + 1] = new(transform.M12, transform.M22, transform.M32, 0);
        if (!paint.Color.Equals(frame.Colors[index]))
        {
            frame.StatesData[first + 2] = DrawingProgram2D.Linear(paint.Color);
            frame.Colors[index] = paint.Color;
        }

        frame.StatesData[first + 3] = clip.Kind == NormalizedClipKind2D.None ? new(0, 0, _target.Description.Width, _target.Description.Height) : clip.Samples * 0.25f;
    }

    private async Task UpdatePlacementsAsync(Frame frame, DrawList2D source, StrokePathCommand2D[] strokes, Matrix3x2 pixels, CancellationToken cancellationToken)
    {
        long started = Stopwatch.GetTimestamp();
        UpdateShapeStates(frame, strokes, pixels, cancellationToken);

        for (int index = 0; index < frame.Parts.Count; index++)
        {
            Part part = frame.Parts[index];
            if (part.Common is not null)
            {
                frame.Parts[index] = part with { Common = new DrawList2D(source.Commands.Skip(part.FirstCommand).Take(part.CommandCount).ToArray()) };
            }
        }

        long layoutReady = Stopwatch.GetTimestamp();
        await frame.Data!.UpdateAsync(frame.StatesData, cancellationToken, destinationOffset: frame.DynamicOffset).ConfigureAwait(false);
        LastUploadBytes = frame.Data.TransferBytes;
        frame.Source = source;
        LastPreparation = new(0, Stopwatch.GetElapsedTime(started, layoutReady).TotalMilliseconds, 0, Stopwatch.GetElapsedTime(layoutReady).TotalMilliseconds, 0, true);
    }

    private IGraphicsPipeline Pipeline(string vertex, string fragment)
    {
        IGraphicsShader vs = Own(_device.CreateShader(DrawingShaders2D.Get(vertex)));
        IGraphicsShader fs = Own(_device.CreateShader(DrawingShaders2D.Get(fragment)));
        return Own(_device.CreateGraphicsPipeline(new() { VertexShader = vs, FragmentShader = fs }));
    }

    private T Own<T>(T value)
        where T : IDisposable
    {
        _owned.Add(value);
        return value;
    }

    private readonly struct PreparationLease(StrokeMethodRenderer2D owner) : IDisposable
    {
        internal PreparationWorkspace Workspace { get; } = _workspaces.Get();

        public void Dispose()
        {
            // Only successful preparation publishes a frame. An interrupted
            // upload must not satisfy the next call's geometry identity check.
            if (owner._frame is null)
            {
                owner._geometry.Clear();
                owner._geometryBytes = 0;
                owner._primitiveCount = 0;
                owner._shapeCache?.Clear();
            }

            _workspaces.Return(Workspace);
        }
    }

    // Leased to one asynchronous preparation. No frame, cache or GPU
    // command references these lists once their active spans have been copied.
    private sealed class PreparationWorkspace
    {
        internal List<Vector4> Upload { get; } = [];

        internal List<Vector4> Shape { get; } = [];

        internal List<(Geometry Geometry, int[]? Primitives)> Regions { get; } = [];

        internal Dictionary<int, int> Circles { get; } = [];

        internal SortedDictionary<int, List<Vector4>> Groups { get; } = [];
    }

    private sealed class WorkspacePolicy : PooledObjectPolicy<PreparationWorkspace>
    {
        public override PreparationWorkspace Create() => new();

        public override bool Return(PreparationWorkspace obj)
        {
            obj.Upload.Clear();
            obj.Shape.Clear();
            obj.Regions.Clear();
            obj.Circles.Clear();
            long capacity = (long)obj.Upload.Capacity + obj.Shape.Capacity + obj.Regions.Capacity;
            foreach (List<Vector4> group in obj.Groups.Values)
            {
                group.Clear();
                capacity += group.Capacity;
            }

            // Keep at most 4 MiB of array storage per idle workspace.
            return capacity <= 4 * 1024 * 1024 / 16 && obj.Groups.Count <= 64;
        }
    }

    private sealed class CommonScene
    {
        internal CommonScene(DrawList2D content)
        {
            Content = content;
            Node = Scene.Insert(Scene.Root, 0, content);
        }

        internal DrawingScene2D Scene { get; } = new();

        internal DrawingNodeId2D Node { get; }

        internal DrawList2D Content { get; set; }
    }

    private sealed record Geometry(Path2D Path, StrokeStyle2D Style, Matrix3x2 Linear, Vector4[] Data, int First, int Count, int Divisions, StrokeRegionIndex2D.Region[] Regions, Vector4[] PrimitiveBounds);

    private sealed record Part(DrawList2D? Common, Page? Page, int FirstCommand = 0, int CommandCount = 0);

    private sealed record Slot(int Shape, Vector4 Bounds);

    private sealed record Group(int Vertices, int First, int Count);

    private sealed class StripJob(Vector4[] data, Matrix3x2 transform, ScissorRect bounds, NormalizedClip2D clip, Vector4 color, Page page)
    {
        internal Vector4[] Data { get; set; } = data;

        internal Matrix3x2 Transform { get; set; } = transform;

        internal ScissorRect Bounds { get; set; } = bounds;

        internal NormalizedClip2D Clip { get; set; } = clip;

        internal Vector4 Color { get; set; } = color;

        internal Page Page { get; set; } = page;

        internal List<Vector4> Output { get; } = [];
    }

    private sealed class Page(int first)
    {
        private int _x;
        private int _y;
        private int _row;

        internal uint CacheWidth { get; private set; }

        internal uint CacheHeight { get; private set; }

        internal long CacheBytes => Math.Max(65536L, (long)CacheWidth * CacheHeight) + 4096;

        internal CachedMask? Cache { get; set; }

        internal int First { get; } = first;

        internal int Count { get; set; }

        internal bool Visible { get; set; } = true;

        internal int FirstStrip { get; set; }

        internal int StripCount { get; set; }

        internal List<Group> Groups { get; } = [];

        internal IGraphicsTexture? Atlas { get; set; }

        internal IGraphicsTextureView? View { get; set; }

        internal ArgumentTablePlan? Plan { get; set; }

        internal ShaderResources? Resources { get; set; }

        internal ShaderResources? MaskResources { get; set; }

        internal IGpuRef<Vector4>? GeometryRef { get; set; }

        internal IGpuRef<Vector4>? FrameRef { get; set; }

        internal IGpuRef<Vector4>? MaskFrameRef { get; set; }

        internal IGpuRef<IGraphicsTextureView>? AtlasRef { get; set; }

        internal IGpuRef<IGraphicsSampler>? SamplerRef { get; set; }

        internal IGpuRef<uint>? CoverageRef { get; set; }

        internal IGpuRef<uint>? ComputeCoverageRef { get; set; }

        // The immutable scene has a fixed local clip. Compact its intersecting
        // rectangles without changing either scratch placement or painter order.
        internal void PackCache(Frame frame, List<Vector4> metadata)
        {
            var regions = new List<(int Index, int Width, int Height)>(Count);
            for (int index = First; index < First + Count; index++)
            {
                Slot slot = frame.Slots[index];
                int state = slot.Shape * 4;
                float x = slot.Bounds.X + MathF.Floor(frame.StatesData[state].Z);
                float y = slot.Bounds.Y + MathF.Floor(frame.StatesData[state + 1].Z);
                Vector4 clip = frame.StatesData[state + 3];

                // Raster edges snap to the subpixel grid. At a shared edge a
                // fractional camera may interpolate just outside this region.
                // Preserve the adjacent scratch sample on both sides as well.
                int width = (int)(MathF.Min(x + slot.Bounds.Z + 1, MathF.Ceiling(clip.Z)) - MathF.Max(x - 1, MathF.Floor(clip.X)));
                int height = (int)(MathF.Min(y + slot.Bounds.W + 1, MathF.Ceiling(clip.W)) - MathF.Max(y - 1, MathF.Floor(clip.Y)));
                if (width > 0 && height > 0)
                {
                    regions.Add((index, width, height));
                }
            }

            regions.Sort(static (a, b) => b.Height.CompareTo(a.Height));
            int left = 0, top = 0, right = 0, bottom = 0;
            foreach ((int index, int width, int height) in regions)
            {
                if (left + width > AtlasLogical)
                {
                    left = 0;
                    top = bottom;
                }

                int address = (index * 7) + 5;
                Vector4 descriptor = metadata[address];
                metadata[address] = new(left, top, descriptor.Z, descriptor.W);
                left += width;
                right = Math.Max(right, left);
                bottom = Math.Max(bottom, top + height);
            }

            if (bottom <= AtlasLogical)
            {
                CacheWidth = (uint)right;
                CacheHeight = (uint)bottom;
            }
        }

        internal bool TryPlace(ScissorRect bounds, out int x, out int y)
        {
            if (_x + bounds.Width > AtlasLogical)
            {
                _x = 0;
                _y += _row;
                _row = 0;
            }

            x = _x;
            y = _y;
            if (_y + bounds.Height > AtlasLogical)
            {
                return false;
            }

            _x += (int)bounds.Width;
            _row = Math.Max(_row, (int)bounds.Height);
            return true;
        }
    }

    // Preserve the original 8192-square projection and its raster rounding on the
    // cold frame. Only the clipped 4x4 sample counts survive between frames.
    private sealed class CachedMask : IDisposable
    {
        private readonly IDisposable _budget;
        private readonly IGraphicsTexture _texture;
        private readonly IGraphicsTextureView _view;
        private readonly ArgumentTablePlan _plan;

        internal CachedMask(IGraphicDevice device, IGraphicsBuffer<Vector4> data, IGraphicsSampler sampler, uint width, uint height, IDisposable budget)
        {
            _budget = budget;
            IGraphicsTexture? texture = null;
            IGraphicsTextureView? view = null;
            ArgumentTablePlan? plan = null;
            try
            {
                _texture = texture = device.CreateTexture(new() { Width = width, Height = height, Format = TextureFormat.R8Unorm, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled });
                _view = view = texture.CreateView();
                _plan = plan = new(device);
                Resources = plan.CreateShaderResources();
                Resources.RegisterBuffer(data.SliceElements(0, data.Count), value => FrameRef = value);
                Resources.RegisterTexture(view, value => AtlasRef = value);
                Resources.RegisterSampler(sampler, value => SamplerRef = value);
                plan.Materialize(shareTables: false);
            }
            catch
            {
                plan?.Dispose();
                view?.Dispose();
                texture?.Dispose();
                budget.Dispose();
                throw;
            }
        }

        internal bool Recorded { get; set; }

        internal bool Ready { get; set; }

        internal ShaderResources Resources { get; }

        internal Vector2 Size => new(_texture.Width, _texture.Height);

        internal long Bytes => (long)_texture.Width * _texture.Height;

        internal IGpuRef<Vector4>? FrameRef { get; private set; }

        internal IGpuRef<IGraphicsTextureView>? AtlasRef { get; private set; }

        internal IGpuRef<IGraphicsSampler>? SamplerRef { get; private set; }

        public void Dispose()
        {
            _plan.Dispose();
            _view.Dispose();
            _texture.Dispose();
            _budget.Dispose();
        }

        internal void Capture(IGraphicsCommandBuffer commands, Page page, IGraphicsPipeline pipeline, BarrierScope write, BarrierScope read)
        {
            commands.Barrier(new TextureBarrierDesc { Texture = _texture, Range = new(0, 1, 0, 1), Before = Recorded ? read : default, After = write, BeforeState = Recorded ? TextureState.Sampled : TextureState.Undefined, AfterState = TextureState.ColorAttachment });
            IRenderEncoder encoder = commands.BeginRenderPass(new() { Label = "drawing2d.stroke-cache", ColorAttachments = [new() { View = _view, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store }] });
            SetState(encoder, pipeline, _texture.Width, _texture.Height, false, blend: false);
            var arguments = new StrokeResolveArguments2D(page.FrameRef!, page.AtlasRef!, page.SamplerRef!, Size, new(AtlasLogical * 4), (uint)page.First, cacheMode: 1);
            page.Resources!.Draw(encoder, in arguments, 6, (uint)page.Count);
            encoder.End();
            commands.Barrier(new TextureBarrierDesc { Texture = _texture, Range = new(0, 1, 0, 1), Before = write, After = read, BeforeState = TextureState.ColorAttachment, AfterState = TextureState.Sampled });
            Recorded = true;
        }
    }

    // Scratch storage is reused after GPU completion, but its coverage is regenerated.
    private sealed class Scratch : IDisposable
    {
        private readonly Scratch? _shared;
        private bool _used;

        internal Scratch(IGraphicDevice device, StrokeRenderingMethod2D method, Scratch? shared = null)
        {
            _shared = shared;
            if (shared is not null)
            {
                Coverage = shared.Coverage;
                Atlas = shared.Atlas;
                View = shared.View;
                return;
            }

            if (method == StrokeRenderingMethod2D.ComputeTiles)
            {
                Coverage = device.CreateBuffer<uint>(new() { Count = AtlasLogical * AtlasLogical, Usage = BufferUsage.ShaderRead | BufferUsage.ShaderWrite | BufferUsage.CopyDestination, Memory = MemoryPreference.Automatic });
            }
            else if (method != StrokeRenderingMethod2D.SparseStrips)
            {
                Atlas = device.CreateTexture(new() { Width = AtlasLogical * 4, Height = AtlasLogical * 4, Format = TextureFormat.R8Unorm, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled });
                try
                {
                    View = Atlas.CreateView();
                }
                catch
                {
                    Atlas.Dispose();
                    throw;
                }
            }
        }

        internal IGraphicsTexture? Atlas { get; }

        internal IGraphicsTextureView? View { get; }

        internal IGraphicsBuffer<uint>? Coverage { get; }

        internal bool Used
        {
            get => _shared?.Used ?? _used;
            set
            {
                if (_shared is not null)
                {
                    _shared.Used = value;
                }
                else
                {
                    _used = value;
                }
            }
        }

        internal Buffer? Data { get; private set; }

        internal Page? Bindings { get; set; }

        internal long Bytes => checked((Data?.Bytes ?? 0) + (_shared is not null ? 0 : (long)(Coverage?.SizeInBytes ?? 0) + (Atlas is null ? 0 : (long)AtlasLogical * AtlasLogical * 16)));

        public void Dispose()
        {
            InvalidateBindings();
            Data?.Dispose();
            if (_shared is null)
            {
                View?.Dispose();
                Atlas?.Dispose();
                Coverage?.Dispose();
            }
        }

        internal void InvalidateBindings()
        {
            Bindings?.Plan?.Dispose();
            Bindings = null;
        }

        internal async Task<Buffer> UpdateAsync(IGraphicDevice device, List<Vector4> data, CancellationToken cancellationToken)
        {
            if (Data is null || (ulong)data.Count > Data.Device.Count)
            {
                InvalidateBindings();
                Data?.Dispose();
                Data = null;
                Data = await Buffer.CreateAsync(device, data, cancellationToken, capacity: checked(data.Count + (data.Count / 4))).ConfigureAwait(false);
            }
            else
            {
                await Data.UpdateListAsync(data, cancellationToken).ConfigureAwait(false);
            }

            return Data;
        }
    }

    private sealed class Frame(IGraphicDevice device, DrawList2D source, Scratch scratch) : IDisposable
    {
        internal DrawList2D Source { get; set; } = source;

        internal Vector2[] Anchors { get; init; } = [];

        internal bool AllRegions { get; init; }

        internal List<Slot> Slots { get; } = [];

        internal Vector4[] StatesData { get; set; } = [];

        internal SRgba<float>[] Colors { get; set; } = [];

        internal int DynamicOffset { get; set; }

        internal List<Page> Pages { get; } = [];

        internal List<Part> Parts { get; } = [];

        internal List<IDisposable> Pending { get; } = [];

        internal List<PreparedDrawingFrame2D> RetainedPending { get; } = [];

        internal Buffer? Data { get; set; }

        internal int StripCount { get; set; }

        internal bool AtlasUsed { get => scratch.Used; set => scratch.Used = value; }

        internal IGraphicsBuffer<uint>? Coverage { get; set; }

        public void Dispose()
        {
            foreach (IDisposable value in Pending)
            {
                value.Dispose();
            }

            Pending.Clear();
            foreach (PreparedDrawingFrame2D pending in RetainedPending)
            {
                pending.Dispose();
            }

            RetainedPending.Clear();
            foreach (Page page in Pages)
            {
                page.Cache?.Dispose();
                page.Cache = null;
            }
        }

        internal bool CanReuse(DrawList2D next, StrokePathCommand2D[] strokes, Matrix3x2 pixels)
        {
            if (Source.Commands.Count != next.Commands.Count)
            {
                return false;
            }

            for (int index = 0; index < next.Commands.Count; index++)
            {
                if ((Source.Commands[index] is StrokePathCommand2D) != (next.Commands[index] is StrokePathCommand2D))
                {
                    return false;
                }
            }

            if (AllRegions)
            {
                return true;
            }

            for (int index = 0; index < strokes.Length; index++)
            {
                Vector2 current = (strokes[index].State.Transform * pixels).Translation;
                var delta = Vector2.Abs(new(MathF.Floor(current.X) - MathF.Floor(Anchors[index].X), MathF.Floor(current.Y) - MathF.Floor(Anchors[index].Y)));
                if (delta.X > PlacementGuard || delta.Y > PlacementGuard)
                {
                    return false;
                }
            }

            return true;
        }

        internal Task InitializePageAsync(Page page, StrokeRenderingMethod2D method, Buffer? geometry, IGraphicsSampler sampler, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!ReferenceEquals(page, Pages[0]) || scratch.Bindings is not null)
            {
                Page shared = scratch.Bindings ?? Pages[0];
                Coverage = scratch.Coverage;
                page.Resources = shared.Resources;
                page.MaskResources = shared.MaskResources;
                page.GeometryRef = shared.GeometryRef;
                page.FrameRef = shared.FrameRef;
                page.MaskFrameRef = shared.MaskFrameRef;
                page.AtlasRef = shared.AtlasRef;
                page.SamplerRef = shared.SamplerRef;
                page.Atlas = shared.Atlas;
                page.View = shared.View;
                page.CoverageRef = shared.CoverageRef;
                page.ComputeCoverageRef = shared.ComputeCoverageRef;
                return Task.CompletedTask;
            }

            page.Plan = new(device);
            page.Resources = page.Plan.CreateShaderResources();
            page.Resources.RegisterBuffer(Data!.Device.SliceElements(0, Data.Device.Count), reference => page.FrameRef = reference);
            if (method == StrokeRenderingMethod2D.ComputeTiles)
            {
                Coverage = scratch.Coverage!;
                page.Resources.RegisterBuffer(Coverage.SliceElements(0, Coverage.Count), reference => page.CoverageRef = reference);
                page.MaskResources = page.Plan.CreateShaderResources();
                page.Plan.ConfigureExecution(page.MaskResources, 0, graphics: false);
                page.MaskResources.RegisterBuffer(geometry!.Device.SliceElements(0, geometry.Device.Count), reference => page.GeometryRef = reference);
                page.MaskResources.RegisterBuffer(Data.Device.SliceElements(0, Data.Device.Count), reference => page.MaskFrameRef = reference);
                page.MaskResources.RegisterBuffer(Coverage.SliceElements(0, Coverage.Count), reference => page.ComputeCoverageRef = reference, ArgumentBufferAccess.Write);
            }
            else if (method != StrokeRenderingMethod2D.SparseStrips)
            {
                page.Atlas = scratch.Atlas!;
                page.View = scratch.View!;
                page.MaskResources = page.Plan.CreateShaderResources();
                page.MaskResources.RegisterBuffer(geometry!.Device.SliceElements(0, geometry.Device.Count), reference => page.GeometryRef = reference);
                page.MaskResources.RegisterBuffer(Data.Device.SliceElements(0, Data.Device.Count), reference => page.MaskFrameRef = reference);
                page.Resources.RegisterTexture(page.View, reference => page.AtlasRef = reference);
                page.Resources.RegisterSampler(sampler, reference => page.SamplerRef = reference);
            }

            page.Plan.Materialize(shareTables: false);
            scratch.Bindings = page;
            return Task.CompletedTask;
        }
    }

    private sealed class Buffer(IGraphicsBuffer<Vector4> upload, IGraphicsBuffer<Vector4> device, int length) : IDisposable
    {
        private bool _copied;
        private bool _used;
        private int _length = Math.Max(1, length);
        private int _offset;

        internal IGraphicsBuffer<Vector4> Device { get; } = device;

        internal long Bytes => checked((long)(upload.SizeInBytes + Device.SizeInBytes));

        internal long TransferBytes => checked((long)_length * 16);

        internal long PendingBytes => _copied ? 0 : TransferBytes;

        public void Dispose()
        {
            Device.Dispose();
            upload.Dispose();
        }

        internal static async Task<Buffer> CreateAsync(IGraphicDevice device, List<Vector4> data, CancellationToken cancellationToken, int capacity = 0)
        {
            ulong count = (ulong)Math.Max(1, Math.Max(data.Count, capacity));
            ulong limit = device.Caps.MaxStorageBufferBindingSize;
            if (count > device.Caps.MaxBufferSize / 16 || (limit != 0 && count > limit / 16))
            {
                throw new NotSupportedException("Stroke inputs exceed the device storage buffer limit.");
            }

            IGraphicsBuffer<Vector4> upload = device.CreateBuffer<Vector4>(new() { Count = count, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload });
            IGraphicsBuffer<Vector4>? destination = null;
            try
            {
                destination = device.CreateBuffer<Vector4>(new() { Count = count, Usage = BufferUsage.CopyDestination | BufferUsage.ShaderRead, Memory = MemoryPreference.Automatic });
                var buffer = new Buffer(upload, destination, data.Count);
                await buffer.UpdateListAsync(data, cancellationToken).ConfigureAwait(false);
                return buffer;
            }
            catch
            {
                destination?.Dispose();
                upload.Dispose();
                throw;
            }
        }

        internal async Task UpdateAsync(Vector4[] data, CancellationToken cancellationToken, int count = -1, int destinationOffset = 0)
        {
            int used = count < 0 ? data.Length : count;
            await upload.MapAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (used != 0)
                {
                    upload.CopyFrom(data.AsSpan(0, used));
                }
            }
            finally
            {
                upload.Unmap();
            }

            _length = Math.Max(1, used);
            _offset = destinationOffset;
            _copied = false;
        }

        internal async Task UpdateListAsync(List<Vector4> data, CancellationToken cancellationToken)
        {
            await upload.MapAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (data.Count != 0)
                {
                    upload.CopyFrom(CollectionsMarshal.AsSpan(data));
                }
            }
            finally
            {
                upload.Unmap();
            }

            _length = Math.Max(1, data.Count);
            _offset = 0;
            _copied = false;
        }

        internal void Record(IGraphicsCommandBuffer commands)
        {
            if (_copied)
            {
                return;
            }

            if (_used)
            {
                commands.Barrier(new BufferBarrierDesc<Vector4> { Buffer = Device.SliceElements(0, Device.Count), Before = new(PipelineStage.VertexShader | PipelineStage.FragmentShader | PipelineStage.ComputeShader, ResourceAccess.ShaderRead), After = new(PipelineStage.Copy, ResourceAccess.CopyWrite) });
            }

            commands.CopyBuffer(upload.SliceElements(0, (ulong)_length), Device.SliceElements((ulong)_offset, (ulong)_length));
            commands.Barrier(new BufferBarrierDesc<Vector4> { Buffer = Device.SliceElements(0, Device.Count), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.VertexShader | PipelineStage.FragmentShader | PipelineStage.ComputeShader, ResourceAccess.ShaderRead) });
            _copied = true;
            _used = true;
        }
    }
}
