namespace Lumyte.Graphics.Drawing2D;

/// <summary>Builds bounded reusable CPU analysis without a device, submission, or rendered images.</summary>
public static class DrawingContentCompiler2D
{
    /// <summary>Analyzes immutable content and constructs local geometry and spatial indices.</summary>
    /// <param name="content">The immutable input.</param>
    /// <param name="options">Precision hints and the positive CPU reservation.</param>
    /// <param name="cancellationToken">Cancels before publishing the complete result.</param>
    /// <returns>The complete reusable CPU snapshot.</returns>
    public static PrecomputedDrawingContent2D Precompute(DrawList2D content, DrawingContentPrecomputationOptions2D options, CancellationToken cancellationToken = default)
        => BuildAsync(content, options, null, cancellationToken).GetAwaiter().GetResult();

    /// <summary>Builds replacement content, sharing compatible shape analysis with a previous result.</summary>
    /// <param name="content">The replacement input.</param>
    /// <param name="options">Precision hints and the positive CPU reservation.</param>
    /// <param name="reusable">The unchanged source of compatible geometry; never modified.</param>
    /// <param name="cancellationToken">Cancels before publishing the complete result.</param>
    /// <returns>The replacement snapshot, sharing individual immutable owners.</returns>
    public static PrecomputedDrawingContent2D Precompute(DrawList2D content, DrawingContentPrecomputationOptions2D options, PrecomputedDrawingContent2D reusable, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reusable);
        return BuildAsync(content, options, reusable, cancellationToken).GetAwaiter().GetResult();
    }

    /// <summary>Estimates retained CPU bytes, counting shared input and derived owners once.</summary>
    /// <param name="contents">The complete result set, without null elements.</param>
    /// <returns>The conservative shared-owner total, or zero for an empty span.</returns>
    public static long EstimateRetainedCpuBytes(ReadOnlySpan<PrecomputedDrawingContent2D> contents)
    {
        var owners = new Dictionary<object, long>(ReferenceEqualityComparer.Instance);
        foreach (PrecomputedDrawingContent2D content in contents)
        {
            ArgumentNullException.ThrowIfNull(content);
            foreach ((object owner, long bytes) in content.Owners)
            {
                owners.TryAdd(owner, bytes);
            }
        }

        return owners.Values.Sum();
    }

    internal static async ValueTask<PrecomputedDrawingContent2D> BuildAsync(DrawList2D content, DrawingContentPrecomputationOptions2D options, PrecomputedDrawingContent2D? reusable, CancellationToken cancellationToken, DrawingPreparationBudget2D? budget = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(options);
        if (!float.IsFinite(options.ExpectedMaximumPhysicalScale) || options.ExpectedMaximumPhysicalScale <= 0 || options.ExpectedMaximumPhysicalScale > float.MaxValue / 128 || options.MaxCpuBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var owners = new Dictionary<object, long>(ReferenceEqualityComparer.Instance);
        var scales = new Dictionary<Path2D, float>(ReferenceEqualityComparer.Instance);
        var paths = new Dictionary<Path2D, PrecomputedPath2D>(ReferenceEqualityComparer.Instance);
        var visited = new Dictionary<DrawList2D, float>(ReferenceEqualityComparer.Instance);
        long bytes = 0;
        await VisitAsync(content, 1).ConfigureAwait(false);
        foreach ((Path2D path, float scale) in scales)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (budget is not null)
            {
                await budget.CheckpointAsync().ConfigureAwait(false);
            }

            try
            {
                PrecomputedPath2D geometry;
                if (reusable is not null && reusable.Paths.TryGetValue(path, out PrecomputedPath2D? old) && old.Scale >= scale)
                {
                    geometry = old;
                }
                else
                {
                    geometry = new(path, scale, options.MaxCpuBytes - bytes, cancellationToken);
                }

                Add(geometry, geometry.Bytes);
                paths.Add(path, geometry);
            }
            catch (NotSupportedException) when (options.AllowDeferredGeometry)
            {
                // The complete original path remains owned; only its optional analysis is absent.
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new(content, paths, owners, scales.Count - paths.Count);

        void Add(object owner, long size)
        {
            if (owners.ContainsKey(owner))
            {
                return;
            }

            if (size > options.MaxCpuBytes - bytes)
            {
                throw new NotSupportedException("Content precomputation exceeds its CPU reservation.");
            }

            owners.Add(owner, size);
            bytes += size;
        }

        async ValueTask VisitAsync(DrawList2D source, float parentScale)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (visited.TryGetValue(source, out float previousScale) && previousScale >= parentScale)
            {
                return;
            }

            visited[source] = parentScale;
            Add(source, checked(256L + (source.Count * 192L)));
            foreach (DrawingCommand2D command in source.DirectCommands)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (budget is not null)
                {
                    await budget.CheckpointAsync().ConfigureAwait(false);
                }

                if (command is ContentReferenceCommand2D reference)
                {
                    Add(reference.Instances, checked(128L + (reference.Instances.Count * 64L)));
                    foreach (ContentReferenceCommand2D.Instance instance in reference.Instances)
                    {
                        await VisitAsync(instance.Content, PrecomputedPath2D.MaximumScale(instance.Transform * command.State.Transform) * parentScale).ConfigureAwait(false);
                    }

                    continue;
                }

                Path2D? path = command switch { FillPathCommand2D fill => fill.Path, StrokePathCommand2D stroke => stroke.Path, _ => null };
                if (path is null)
                {
                    continue;
                }

                Add(path, checked(128L + (path.Segments.Count * 32L)));
                float scale = PrecomputedPath2D.MaximumScale(command.State.Transform) * parentScale * options.ExpectedMaximumPhysicalScale;
                if (!float.IsFinite(scale) || scale > float.MaxValue / 128)
                {
                    throw new NotSupportedException("The precomputation transform exceeds the supported precision range.");
                }

                scale = MathF.Max(scale, 0.0001f);
                if (!scales.TryGetValue(path, out float existing) || existing < scale)
                {
                    scales[path] = scale;
                }
            }
        }
    }
}
