namespace Lumyte.Graphics.Drawing2D;

/// <summary>Publishes asynchronous viewport content without mutating borrowed scenes.</summary>
public sealed partial class DrawingScene2D
{
    internal void QueueViewportContent(DrawingNodeId2D viewport, DrawingNodeId2D node, Task<DrawList2D> content, Rect2D? bounds)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (bounds is { } rectangle)
        {
            ModelValidation2D.Rectangle(rectangle, nameof(bounds));
        }

        lock (_gate)
        {
            EnsureWritable();
            Node child = RequireChild(viewport, node);
            var pending = new PendingContent(content, bounds);
            child.PendingContent?.Discard();
            child.PendingContent = pending;
        }
    }

    internal int PublishViewportContent(DrawingNodeId2D viewport)
    {
        lock (_gate)
        {
            EnsureWritable();
            _ = RequireViewport(viewport);
            int published = 0;
            foreach (Node child in Resolve(viewport).Children)
            {
                if (child.PendingContent is not { Task.IsCompleted: true } pending)
                {
                    continue;
                }

                child.PendingContent = null;
                (DrawList2D content, IDisposable resources) = pending.Task.GetAwaiter().GetResult();
                using (resources)
                {
                    ReplaceViewportContent(viewport, child.Id, content, pending.Bounds);
                }

                published++;
            }

            return published;
        }
    }

    private sealed class PendingContent(Task<DrawList2D> content, Rect2D? bounds)
    {
        internal Task<(DrawList2D Content, IDisposable Resources)> Task { get; } = RetainAsync(content);

        internal Rect2D? Bounds { get; } = bounds;

        internal void Discard()
        {
            _ = Task.ContinueWith(
                completed =>
                {
                    if (completed.IsCompletedSuccessfully)
                    {
                        completed.Result.Resources.Dispose();
                    }
                    else
                    {
                        _ = completed.Exception;
                    }
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }

        private static async Task<(DrawList2D Content, IDisposable Resources)> RetainAsync(Task<DrawList2D> task)
        {
            DrawList2D result = await task.ConfigureAwait(false);
            ArgumentNullException.ThrowIfNull(result);
            return (result, ImageResourceRegistry2D.Retain([result]));
        }
    }
}
