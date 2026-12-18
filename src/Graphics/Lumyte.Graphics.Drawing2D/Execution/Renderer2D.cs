using Lumyte.Graphics.Abstractions;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>Prepares pure drawing batches for direct command-buffer recording without RenderGraph.</summary>
/// <param name="device">The borrowed rendering device.</param>
/// <param name="renderers">The borrowed fixed command renderer table.</param>
/// <param name="resources">Optional borrowed drawing resources; omission uses lazy embedded defaults.</param>
/// <param name="resourceOwner">An optional owner transferred on successful construction and returned after renderer and prepared work finish.</param>
/// <param name="validateResources">An optional runtime validation invoked before preparation and recording.</param>
/// <param name="retentionOptions">Optional bounds for retained frames and idle compiled assets.</param>
public sealed partial class Renderer2D(IGraphicDevice device, DrawingCommandRenderers2D renderers, DrawingResources2D? resources = null, IDisposable? resourceOwner = null, Action? validateResources = null, DrawingRetentionOptions2D? retentionOptions = null) : IDisposable
{
    private readonly IGraphicDevice _device = device ?? throw new ArgumentNullException(nameof(device));
    private readonly DrawingCommandRenderers2D _renderers = renderers ?? throw new ArgumentNullException(nameof(renderers));
    private readonly DrawingResourceState2D _resources = new(device, resources, resourceOwner, validateResources, retentionOptions?.MaxCachedBytes ?? 64 * 1024 * 1024);
    private readonly RetainedDrawingCache2D _retained = new(retentionOptions ?? new());
    private bool _disposed;
    private int _preparing;

    /// <summary>Initializes a new instance of the <see cref="Renderer2D"/> class.Preserves the original five-parameter constructor binary signature.</summary>
    /// <param name="device">The borrowed rendering device.</param>
    /// <param name="renderers">The borrowed fixed command renderer table.</param>
    /// <param name="resources">Optional borrowed drawing resources.</param>
    /// <param name="resourceOwner">An optional transferred resource owner.</param>
    /// <param name="validateResources">An optional runtime resource validator.</param>
    public Renderer2D(IGraphicDevice device, DrawingCommandRenderers2D renderers, DrawingResources2D? resources, IDisposable? resourceOwner, Action? validateResources)
        : this(device, renderers, resources, resourceOwner, validateResources, null)
    {
    }

    /// <summary>Gets the path fill policy for direct lists and retained scenes.</summary>
    public DrawingPathFillMode2D PathFillMode { get; init; } = DrawingPathFillMode2D.Auto;

    /// <summary>Gets the stroke policy for direct lists and retained scenes.</summary>
    public DrawingPathStrokeMode2D PathStrokeMode { get; init; } = DrawingPathStrokeMode2D.Auto;

    /// <summary>Gets the argument table policy used for direct and retained preparation.</summary>
    public DrawingArgumentTableMode ArgumentTableMode { get; init; } = DrawingArgumentTableMode.Auto;

    /// <summary>Prepares one-shot batches; creates no RenderGraph and never submits work.</summary>
    /// <param name="list">The pure drawing snapshot.</param>
    /// <param name="target">The borrowed target, in ColorAttachment state at Record.</param>
    /// <param name="cancellationToken">The preparation cancellation token.</param>
    /// <returns>The fixed-resource owner and direct command recording.</returns>
    public async ValueTask<PreparedDraw2D> PrepareAsync(DrawList2D list, RenderTarget2D target, CancellationToken cancellationToken = default)
    {
        using var profile = DrawingProfileScope.Start(1, root: true);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ArgumentNullException.ThrowIfNull(list);
            ArgumentNullException.ThrowIfNull(target);
            ArgumentNullException.ThrowIfNull(target.View);
            Tiling?.Validate();
            ValidateView(target.View);
            var info = new DrawingTargetInfo2D { Description = Describe(target.View.Texture), PixelScale = target.PixelScale, LoadOp = target.LoadOp, ClearColor = target.ClearColor };
            ValidateTarget(info);
            cancellationToken.ThrowIfCancellationRequested();
            if (Interlocked.CompareExchange(ref _preparing, 1, 0) != 0)
            {
                throw new InvalidOperationException("Concurrent preparation using one Renderer2D is not supported.");
            }

            var batches = new List<IPreparedCommandBatch2D>();
            IDisposable? imageResources = null;
            try
            {
                imageResources = ImageResourceRegistry2D.Retain([list]);
                _retained.BindStorageOwner(_resources);
                _retained.RetryCleanup();
                var plan = new DrawingArgumentPlan2D(_device) { ArgumentTableMode = ArgumentTableMode };
                using IDisposable planOwner = _resources.CleanupOwner(plan);
                var context = new RenderPreparationContext2D(_device, info with { LoadOp = AttachmentLoadOp.Load }, _resources, plan, Tiling);
                int index = 0;
                using (var build = DrawingProfileScope.Start(4))
                {
                    try
                    {
                        while (index < list.Commands.Count)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            IPreparedCommandBatch2D batch = IsBuiltinRenderer(list.Commands[index]) && context.RecordResources() is not null
                                ? await PrepareBuiltinAsync(context, list, ref index, cancellationToken).ConfigureAwait(false)
                                : list.Commands[index] switch
                                {
                                    FillRectCommand2D => await _renderers.FillRect.PrepareAsync(context, TakeBatch<FillRectCommand2D>(list, ref index, list.Commands.Count), cancellationToken).ConfigureAwait(false),
                                    FillRoundedRectCommand2D => await _renderers.FillRoundedRect.PrepareAsync(context, TakeBatch<FillRoundedRectCommand2D>(list, ref index, list.Commands.Count), cancellationToken).ConfigureAwait(false),
                                    FillCircleCommand2D => await _renderers.FillCircle.PrepareAsync(context, TakeBatch<FillCircleCommand2D>(list, ref index, list.Commands.Count), cancellationToken).ConfigureAwait(false),
                                    DrawLineCommand2D => await _renderers.DrawLine.PrepareAsync(context, TakeBatch<DrawLineCommand2D>(list, ref index, list.Commands.Count), cancellationToken).ConfigureAwait(false),
                                    FillPathCommand2D => await _renderers.FillPath.PrepareAsync(context, TakeBatch<FillPathCommand2D>(list, ref index, list.Commands.Count), cancellationToken).ConfigureAwait(false),
                                    StrokePathCommand2D => await _renderers.StrokePath.PrepareAsync(context, TakeBatch<StrokePathCommand2D>(list, ref index, list.Commands.Count), cancellationToken).ConfigureAwait(false),
                                    DrawImageCommand2D => await _renderers.DrawImage.PrepareAsync(context, TakeBatch<DrawImageCommand2D>(list, ref index, list.Commands.Count), cancellationToken).ConfigureAwait(false),
                                    DrawCoverageMaskCommand2D => await _renderers.DrawCoverageMask.PrepareAsync(context, TakeBatch<DrawCoverageMaskCommand2D>(list, ref index, list.Commands.Count), cancellationToken).ConfigureAwait(false),
                                    DrawDistanceFieldCommand2D => await _renderers.DrawDistanceField.PrepareAsync(context, TakeBatch<DrawDistanceFieldCommand2D>(list, ref index, list.Commands.Count), cancellationToken).ConfigureAwait(false),
                                    DrawMeshCommand2D => await _renderers.DrawMesh.PrepareAsync(context, TakeBatch<DrawMeshCommand2D>(list, ref index, list.Commands.Count), cancellationToken).ConfigureAwait(false),
                                    DrawPaintGraphCommand2D => await _renderers.DrawPaintGraph.PrepareAsync(context, TakeBatch<DrawPaintGraphCommand2D>(list, ref index, list.Commands.Count), cancellationToken).ConfigureAwait(false),
                                    _ => throw new NotSupportedException("Layer and effect commands require RenderGraphCanvas2D."),
                                };
                            ArgumentNullException.ThrowIfNull(batch);
                            batches.Add(batch);
                        }

                        build?.Success();
                    }
                    catch (Exception error)
                    {
                        build?.Failure(error);
                        throw;
                    }
                    finally
                    {
                        build?.Counter(5, batches.Count);
                    }
                }

                await plan.SealAsync(cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                profile?.Success();
                var prepared = new PreparedDraw2D(target, batches, profile?.Context, imageResources);
                imageResources = null;
                return prepared;
            }
            catch (Exception preparationFailure)
            {
                _retained.QueueCleanup(new RetainedBatchRun2D(batches, false));
                try
                {
                    _retained.RetryCleanup();
                }
                catch (Exception cleanupFailure)
                {
                    throw new AggregateException("Preparation and cleanup failed; the renderer owns pending retries.", preparationFailure, cleanupFailure);
                }

                throw;
            }
            finally
            {
                imageResources?.Dispose();
                Volatile.Write(ref _preparing, 0);
            }
        }
        catch (Exception error)
        {
            profile?.Failure(error);
            throw;
        }
        finally
        {
            if (list is not null)
            {
                profile?.Counter(1, list.Commands.Count);
            }
        }
    }

    /// <summary>Returns this renderer's resource ownership without waiting for GPU work.</summary>
    public void Dispose()
    {
        _disposed = true;
        _preparationQueue?.Dispose();
        _retained.Dispose();
        _resources.Dispose();
    }

    private static TextureDesc Describe(IGraphicsTexture texture) => new()
    {
        Width = texture.Width,
        Height = texture.Height,
        MipLevels = texture.MipLevels,
        ArrayLayers = texture.ArrayLayers,
        Format = texture.Format,
        Usage = texture.Usage,
    };

    private static void ValidateView(IGraphicsTextureView view)
    {
        TextureViewInfo info = view.Info;
        if (info.Dimension != TextureViewDimension.D2 || info.BaseMipLevel != 0 || info.MipLevelCount != 1 || info.BaseArrayLayer != 0 || info.ArrayLayerCount != 1)
        {
            throw new ArgumentException("The drawing target must be a whole single-mip, single-layer D2 view.", nameof(view));
        }
    }

    private static void ValidateTarget(DrawingTargetInfo2D target)
    {
        ArgumentNullException.ThrowIfNull(target.Description);
        TextureDesc desc = target.Description;
        if (desc.Width == 0 || desc.Height == 0 || desc.Width > int.MaxValue || desc.Height > int.MaxValue
            || desc.MipLevels != 1 || desc.ArrayLayers != 1
            || (desc.Usage & TextureUsage.RenderAttachment) == 0 || desc.Format is not (TextureFormat.Rgba8Srgb or TextureFormat.Rgba16Float))
        {
            throw new ArgumentException("The target must be a positive, single-mip, single-layer Rgba8Srgb or Rgba16Float attachment.", nameof(target));
        }

        if (!float.IsFinite(target.PixelScale) || target.PixelScale <= 0 || !IsInteger(target.PixelOrigin.X) || !IsInteger(target.PixelOrigin.Y)
            || !Enum.IsDefined(target.LoadOp) || !ValidColor(target.ClearColor))
        {
            throw new ArgumentException("The target scale, origin, load operation, and clear color must be valid.", nameof(target));
        }

        _ = checked((int)target.PixelOrigin.X + (int)desc.Width);
        _ = checked((int)target.PixelOrigin.Y + (int)desc.Height);
    }

    private static bool IsInteger(float value) => float.IsFinite(value) && value == MathF.Truncate(value) && value >= int.MinValue && (double)value <= int.MaxValue;

    private static bool ValidColor(SRgba<float> color) => ValidChannel(color.R) && ValidChannel(color.G) && ValidChannel(color.B) && ValidChannel(color.A);

    private static bool ValidChannel(float value) => float.IsFinite(value) && value >= 0 && value <= 1;

    private static ReadOnlyMemory<T> TakeBatch<T>(DrawList2D list, ref int index, int end)
        where T : DrawingCommand2D
    {
        IReadOnlyList<DrawingCommand2D> commands = list.Commands;
        ClipStack2D clip = commands[index].State.Clip;
        int begin = index;
        while (index < end && commands[index] is T command && ReferenceEquals(command.State.Clip, clip))
        {
            index++;
        }

        return list.GetCommands<T>(begin, index - begin);
    }

    private ValueTask<IPreparedCommandBatch2D> PrepareBuiltinAsync(RenderPreparationContext2D context, DrawList2D list, ref int index, CancellationToken token, bool allowPathBatches = true)
    {
        int end = list.Commands.Count;
        bool fills = allowPathBatches && PathFillMode != DrawingPathFillMode2D.Analytic
            && _renderers.FillPath is DefaultFillPathRenderer2D && context.CanPrepareScanlines;
        bool strokes = allowPathBatches && PathStrokeMode != DrawingPathStrokeMode2D.Records
            && _renderers.StrokePath is DefaultStrokePathRenderer2D && PreparedStrokePatchBatch2D.Supports(context);
        int cursor = index;
        while ((fills || strokes) && cursor < end && IsBuiltinRenderer(list.Commands[cursor]))
        {
            int first = cursor;
            long segments = 0;
            bool strokeRun = strokes && list.Commands[cursor] is StrokePathCommand2D;
            if (strokeRun)
            {
                while (cursor < end && list.Commands[cursor] is StrokePathCommand2D { Paint.Root: SolidPaintNode2D, Style.EdgeSoftness: 0 } stroke
                    && PreparedScanlineBatch2D.SupportsClip(context, stroke.State.Clip))
                {
                    segments += stroke.Path.Segments.Count;
                    cursor++;
                }
            }
            else if (fills)
            {
                while (cursor < end && list.Commands[cursor] is FillPathCommand2D fill && PreparedScanlineBatch2D.Supports(context, fill))
                {
                    segments += fill.Path.Segments.Count;
                    cursor++;
                }
            }

            if (first == cursor)
            {
                cursor++;
                continue;
            }

            bool force = strokeRun ? PathStrokeMode == DrawingPathStrokeMode2D.GpuPatches : PathFillMode == DrawingPathFillMode2D.GpuScanline;
            if (force || segments >= 512)
            {
                if (first == index)
                {
                    DrawingCommand2D[] commands = TakeBuiltinBatch(list, ref index, cursor);
                    return strokeRun ? PreparedStrokePatchBatch2D.PrepareAsync(context, commands, token)
                        : PreparedScanlineBatch2D.PrepareAsync(context, commands, token);
                }

                end = first;
                break;
            }
        }

        return PreparedRecordBatch2D.PrepareAsync<DrawingCommand2D>(context, TakeBuiltinBatch(list, ref index, end), token);
    }

    private DrawingCommand2D[] TakeBuiltinBatch(DrawList2D list, ref int index, int end)
    {
        int first = index;
        while (index < end && IsBuiltinRenderer(list.Commands[index]))
        {
            index++;
        }

        var selected = new DrawingCommand2D[index - first];
        for (int i = 0; i < selected.Length; i++)
        {
            selected[i] = list.Commands[first + i];
        }

        return selected;
    }
}
