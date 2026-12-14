namespace Lumyte.Graphics.Drawing2D;

// Packet and image leases follow the same immutable graph. Keep one bounded
// traversal buffer available between insertions without retaining any commands.
internal sealed class DrawingContentGraph2D
{
    private static DrawingContentGraph2D? _spare;

    private readonly HashSet<DrawList2D> _seen = new(ReferenceEqualityComparer.Instance);
    private readonly Stack<DrawList2D> _pending = [];

    internal static void Collect(IEnumerable<DrawList2D> roots, DrawingPacketStore2D.Leases? packets, HashSet<ImageResourceRegistry2D.Resource>? images)
    {
        DrawingContentGraph2D graph = Interlocked.Exchange(ref _spare, null) ?? new();
        try
        {
            foreach (DrawList2D root in roots)
            {
                graph.Push(root);
            }

            while (graph._pending.TryPop(out DrawList2D? content))
            {
                packets?.Retain(content);
                graph.VisitChildren(content, images);
            }
        }
        finally
        {
            if (graph._seen.Count <= 4096)
            {
                graph._seen.Clear();
                graph._pending.Clear();
                Interlocked.CompareExchange(ref _spare, graph, null);
            }
        }
    }

    private void Push(DrawList2D content)
    {
        if (_seen.Add(content))
        {
            _pending.Push(content);
        }
    }

    private void VisitChildren(DrawList2D content, HashSet<ImageResourceRegistry2D.Resource>? images)
    {
        IReadOnlyList<DrawList2D> resources = content.RetainedResourceSources;
        for (int i = 0; i < resources.Count; i++)
        {
            Push(resources[i]);
        }

        if (images is null && !content.NeedsProjection)
        {
            return;
        }

        IReadOnlyList<DrawingCommand2D> commands = content.DirectCommands;
        for (int i = 0; i < commands.Count; i++)
        {
            if (commands[i] is ContentReferenceCommand2D reference)
            {
                for (int j = 0; j < reference.Instances.Count; j++)
                {
                    Push(reference.Instances[j].Content);
                }
            }
            else if (images is not null && commands[i] is DrawImageCommand2D image)
            {
                ImageResourceRegistry2D.CollectImage(image.Image, images);
            }
        }
    }
}
