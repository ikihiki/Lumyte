using System.Numerics;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>Prepares immutable retained drawing assets and completion-safe frames.</summary>
public sealed partial class Renderer2D
{
    /// <summary>Gets cumulative issued cache work and current idle memory bounds; these are not driver-wide counters.</summary>
    public DrawingRetentionStatistics2D RetentionStatistics => _retained.Statistics;

    /// <summary>Prepares retained work while borrowing a live scene guard only until this call completes.</summary>
    /// <param name="source">The caller-owned guard, kept alive across the await.</param>
    /// <param name="target">The caller-owned frame target.</param>
    /// <param name="cancellationToken">Cancels preparation without publishing residency.</param>
    /// <returns>A one-shot completion-safe frame.</returns>
    public ValueTask<PreparedDrawingFrame2D> PrepareAsync(DrawingSceneReadLease2D source, RenderTarget2D target, CancellationToken cancellationToken = default)
        => PrepareRetainedAsync(source, target, cancellationToken);

    /// <summary>Prepares retained work from an explicit immutable snapshot.</summary>
    /// <param name="source">The caller-owned snapshot, kept alive across the await.</param>
    /// <param name="target">The caller-owned frame target.</param>
    /// <param name="cancellationToken">Cancels preparation without publishing residency.</param>
    /// <returns>A one-shot completion-safe frame.</returns>
    public ValueTask<PreparedDrawingFrame2D> PrepareAsync(DrawingSnapshot2D source, RenderTarget2D target, CancellationToken cancellationToken = default)
        => PrepareRetainedAsync(source, target, cancellationToken);

    internal static DrawList2D TransformPages(IReadOnlyList<DrawList2D> pages, Matrix3x2 transform, IReadOnlyList<DrawingSceneClip2D> parentClips, int firstCommand = 0, int commandCount = int.MaxValue)
    {
        var clips = new Dictionary<ClipStack2D, ClipStack2D>(ReferenceEqualityComparer.Instance);
        var result = new List<DrawingCommand2D>();
        int order = 0;
        foreach (DrawList2D page in pages)
        {
            foreach (DrawingCommand2D command in page.DirectCommands)
            {
                if (order++ < firstCommand)
                {
                    continue;
                }

                if (result.Count == commandCount)
                {
                    return new(result);
                }

                if (!clips.TryGetValue(command.State.Clip, out ClipStack2D? clip))
                {
                    var elements = parentClips.Select(c => new ClipElement2D(c.Path, c.Transform, c.Rule) { IsDeviceSpace = c.DeviceSpace }).ToList();
                    elements.AddRange(command.State.Clip.Elements.Select(c => c with { Transform = c.Transform * transform }));
                    clip = new(elements);
                    clips.Add(command.State.Clip, clip);
                }

                if (transform == Matrix3x2.Identity && parentClips.Count == 0)
                {
                    result.Add(command);
                    continue;
                }

                Matrix3x2 combined = command.State.Transform * transform;
                ModelValidation2D.Matrix(combined, nameof(transform));
                result.Add(command with { State = command.State with { Transform = combined, Clip = clip } });
            }
        }

        return new(result);
    }

    private async ValueTask<PreparedDrawingFrame2D> PrepareRetainedAsync(IDrawingSceneSource2D source, RenderTarget2D target, CancellationToken cancellationToken, DrawingFrameOptions2D? frameOptions = null)
    {
        using var profile = DrawingProfileScope.Start(2, root: true);
        long groups = 0;
        long reused = 0;
        long compiled = 0;
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ArgumentNullException.ThrowIfNull(source);
            ArgumentNullException.ThrowIfNull(target);
            ArgumentNullException.ThrowIfNull(target.View);
            Tiling?.Validate();
            ValidateView(target.View);
            var info = new DrawingTargetInfo2D { Description = Describe(target.View.Texture), PixelScale = target.PixelScale, LoadOp = AttachmentLoadOp.Load };
            ValidateTarget(info with { LoadOp = target.LoadOp, ClearColor = target.ClearColor });
            cancellationToken.ThrowIfCancellationRequested();
            if (_device.Status != GraphicsDeviceStatus.Ready)
            {
                throw new InvalidOperationException("Retained preparation requires a ready device.");
            }

            if (Interlocked.CompareExchange(ref _preparing, 1, 0) != 0)
            {
                throw new InvalidOperationException("Concurrent preparation using one Renderer2D is not supported.");
            }

            RetainedDrawingCache2D.FrameLease? frame = null;
            IDisposable? imageResources = null;
            try
            {
                imageResources = ImageResourceRegistry2D.Retain(source.Entries.Select(entry => entry.Content));
                DrawingScene2D? liveScene = (source as DrawingSceneReadLease2D)?.Scene;
                if (liveScene is not null)
                {
                    _retained.BindScene(liveScene);
                }

                SpatialFrame? spatial = frameOptions is null ? null : await PrepareSpatialSourceAsync(source, frameOptions, info.PixelScale, cancellationToken).ConfigureAwait(false);
                IDrawingSceneSource2D selectedSource = spatial?.Source ?? source;
                _retained.BindStorageOwner(_resources);
                frame = _retained.AcquireFrame();
                RetainedDrawingCache2D.AssetList assets = frame.Assets;
                var plan = new DrawingArgumentPlan2D(_device) { ArgumentTableMode = ArgumentTableMode };
                using IDisposable planOwner = _resources.CleanupOwner(plan);
                var context = new RenderPreparationContext2D(_device, info, _resources, plan, Tiling);

                long uploadBudget = frameOptions?.MaximumUploadBytes ?? long.MaxValue;
                var uploading = new HashSet<DrawList2D>(ReferenceEqualityComparer.Instance);
                var failedContents = new HashSet<DrawList2D>(ReferenceEqualityComparer.Instance);
                string? batchFailure = null;

                // Capture only immutable page/property values. The source and its mutable lease
                // are never captured by the returned frame or by cached GPU assets.
                foreach (DrawingSceneEntry2D entry in selectedSource.Entries.Where(entry => entry.Visible))
                {
                    if (entry.Content.RetainedPages.Count != 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        int firstCommand = 0;
                        int commandCount = entry.Content.RetainedPages.Count;
                        DrawList2D[] pages = entry.Content.RetainedPages.Pages.ToArray();
                        var key = new RetainedDrawingCache2D.Key(pages, entry.Transform, entry.Clips.ToArray(), info.Description.Width, info.Description.Height, info.Description.Format, info.PixelScale, firstCommand, commandCount);
                        groups++;
                        DrawingNodeId2D owner = liveScene is null ? default : entry.Node;
                        RetainedDrawingCache2D.Asset? cached = _retained.Take(key, owner, entry.ContentRevision);
                        if (cached is not null)
                        {
                            reused++;
                            ConfigureUpload(cached, entry.Content);
                            assets.Add(cached);
                            continue;
                        }

                        if (frameOptions is { Availability: DrawingFrameAvailability2D.Progressive, MaximumUploadBytes: 0 })
                        {
                            uploading.Add(entry.Content);
                            continue;
                        }

                        DrawList2D transformed;
                        using (var transform = DrawingProfileScope.Start(3))
                        {
                            try
                            {
                                transformed = TransformPages(pages, entry.Transform, entry.Clips, firstCommand, commandCount);
                                transform?.Success();
                            }
                            catch (Exception error)
                            {
                                transform?.Failure(error);
                                throw;
                            }
                        }

                        var batches = new List<IPreparedCommandBatch2D>();
                        try
                        {
                            int index = 0;
                            using (var build = DrawingProfileScope.Start(4))
                            {
                                try
                                {
                                    while (index < transformed.Commands.Count)
                                    {
                                        if (IsBuiltinRenderer(transformed.Commands[index]) && context.RecordResources() is not null)
                                        {
                                            batches.Add(await PreparedRecordBatch2D.PrepareAsync(context, TakeBuiltinBatch(transformed, ref index, transformed.Commands.Count), cancellationToken).ConfigureAwait(false));
                                            continue;
                                        }

                                        batches.Add(await PrepareRetainedBatchAsync(context, transformed, index, cancellationToken).ConfigureAwait(false));

                                        // Match the default contiguous type/clip batching contract.
                                        DrawingCommand2D command = transformed.Commands[index++];
                                        while (index < transformed.Commands.Count && transformed.Commands[index].GetType() == command.GetType() && ReferenceEquals(transformed.Commands[index].State.Clip, command.State.Clip))
                                        {
                                            index++;
                                        }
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

                            _retained.CountCompilation();
                            compiled++;
                            var asset = new RetainedDrawingCache2D.Asset(key, new RetainedBatchRun2D(batches, transformed.Commands.All(IsBuiltinRenderer)), owner, entry.ContentRevision);
                            ConfigureUpload(asset, entry.Content);
                            assets.Add(asset);
                        }
                        catch (NotSupportedException error) when (frameOptions?.Availability == DrawingFrameAvailability2D.Progressive)
                        {
                            if (batches.Count != 0)
                            {
                                _retained.QueueCleanup(new RetainedBatchRun2D(batches, false));
                            }

                            _retained.RetryCleanup();
                            failedContents.Add(entry.Content);
                            batchFailure ??= error.Message;
                        }
                        catch
                        {
                            if (batches.Count != 0)
                            {
                                _retained.QueueCleanup(new RetainedBatchRun2D(batches, false));
                            }

                            throw;
                        }
                    }
                }

                cancellationToken.ThrowIfCancellationRequested();

                await plan.SealAsync(cancellationToken).ConfigureAwait(false);

                _retained.AdmitFrame(frame, frameOptions is null ? null : PreparationOptions.MaxGpuBytes);
                if (frameOptions is not null)
                {
                    PreparationQueue.ValidateCpuBudget();
                }

                // Re-read the guard before returning: disposed sources cannot publish a frame.
                _ = source.Revision;
                RetainedDrawingCache2D cache = _retained;
                RetainedDrawingCache2D.FrameLease ownedFrame = frame;
                profile?.Success();
                var prepared = new PreparedDrawingFrame2D(_device, target, assets, completed => cache.ReleaseFrame(ownedFrame, completed), profile?.Context, cache, imageResources);
                if (spatial is not null && (uploading.Count != 0 || failedContents.Count != 0))
                {
                    uploading.ExceptWith(failedContents);
                    spatial = spatial with { Progress = spatial.Progress with { ReadyGroups = Math.Max(0, spatial.Progress.ReadyGroups - uploading.Count - failedContents.Count), PendingGroups = spatial.Progress.PendingGroups + uploading.Count, FailedGroups = spatial.Progress.FailedGroups + failedContents.Count, Error = spatial.Progress.Error ?? batchFailure } };
                }

                prepared.PreparationProgress = (spatial?.Progress ?? new()) with { CpuBytes = frameOptions is null ? 0 : PreparationQueue.Progress.CpuBytes, PendingUploadBytes = assets.Select(asset => asset.Batch).OfType<RetainedBatchRun2D>().Sum(run => run.PendingUploadBytes) };
                long tiles = Tiling is null ? 1 : (((long)info.Description.Width + Tiling.TileSizePixels - 1) / Tiling.TileSizePixels) * (((long)info.Description.Height + Tiling.TileSizePixels - 1) / Tiling.TileSizePixels);
                bool missing = spatial is not null && (spatial.Progress.PendingGroups != 0 || spatial.Progress.FailedGroups != 0);
                RetainedBatchRun2D[] runs = assets.Select(asset => asset.Batch).OfType<RetainedBatchRun2D>().ToArray();
                prepared.TileStatistics = new() { TotalTiles = tiles, CompleteTiles = missing ? 0 : tiles, References = runs.Sum(run => run.TileReferences), PlanBytes = runs.Sum(run => run.TilePlanBytes), FallbackIntervals = Tiling is null ? 0 : runs.Sum(run => run.TileFallbacks) };
                imageResources = null;
                return prepared;

                void ConfigureUpload(RetainedDrawingCache2D.Asset asset, DrawList2D content)
                {
                    asset.UploadSliceBudget = null;
                    if (frameOptions?.Availability != DrawingFrameAvailability2D.Progressive || asset.Batch is not RetainedBatchRun2D { SupportsPartialUploads: true } run)
                    {
                        return;
                    }

                    long needed = run.PendingUploadBytes;
                    if (needed > uploadBudget)
                    {
                        asset.PartialInitialization = true;
                        asset.UploadSliceBudget = uploadBudget;
                        uploading.Add(content);
                        uploadBudget = 0;
                    }
                    else
                    {
                        uploadBudget -= needed;
                    }
                }
            }
            catch (Exception preparationFailure)
            {
                if (frame is not null)
                {
                    try
                    {
                        foreach (RetainedDrawingCache2D.Asset asset in frame.Assets)
                        {
                            if (!asset.Resident)
                            {
                                asset.PartialInitialization = false;
                            }
                        }

                        _retained.ReleaseFrame(frame, false);
                    }
                    catch (Exception cleanupFailure)
                    {
                        throw new AggregateException("Retained preparation and cleanup both failed; pending resources remain cache-owned.", preparationFailure, cleanupFailure);
                    }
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
            profile?.Counter(2, groups);
            profile?.Counter(3, reused);
            profile?.Counter(4, compiled);
            if (profile is { CountersEnabled: true })
            {
                profile.Snapshot(_retained.Statistics);
            }
        }
    }

    private async ValueTask<IPreparedCommandBatch2D> PrepareRetainedBatchAsync(RenderPreparationContext2D context, DrawList2D list, int index, CancellationToken cancellationToken)
        => list.Commands[index] switch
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

    private bool IsBuiltinRenderer(DrawingCommand2D command) => command switch
    {
        FillRectCommand2D => _renderers.FillRect is DefaultFillRectRenderer2D,
        FillRoundedRectCommand2D => _renderers.FillRoundedRect is DefaultFillRoundedRectRenderer2D,
        FillCircleCommand2D => _renderers.FillCircle is DefaultFillCircleRenderer2D,
        DrawLineCommand2D => _renderers.DrawLine is DefaultDrawLineRenderer2D,
        FillPathCommand2D => _renderers.FillPath is DefaultFillPathRenderer2D,
        StrokePathCommand2D => _renderers.StrokePath is DefaultStrokePathRenderer2D,
        DrawImageCommand2D => _renderers.DrawImage is DefaultDrawImageRenderer2D,
        DrawCoverageMaskCommand2D => _renderers.DrawCoverageMask is DefaultDrawCoverageMaskRenderer2D,
        DrawDistanceFieldCommand2D => _renderers.DrawDistanceField is DefaultDrawDistanceFieldRenderer2D,
        DrawMeshCommand2D => _renderers.DrawMesh is DefaultDrawMeshRenderer2D,
        DrawPaintGraphCommand2D => _renderers.DrawPaintGraph is DefaultDrawPaintGraphRenderer2D,
        _ => false,
    };
}
