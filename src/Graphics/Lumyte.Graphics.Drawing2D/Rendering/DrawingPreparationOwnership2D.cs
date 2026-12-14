namespace Lumyte.Graphics.Drawing2D;

// Input owners are shared across view variants and charged once by the paired cache.
internal static class DrawingPreparationOwnership2D
{
    internal static Dictionary<object, long> Capture(DrawList2D drawing)
    {
        var owners = new Dictionary<object, long>(ReferenceEqualityComparer.Instance);
        var visited = new HashSet<DrawList2D>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<DrawList2D>();
        pending.Push(drawing);
        while (pending.TryPop(out DrawList2D? page))
        {
            if (!visited.Add(page))
            {
                continue;
            }

            owners.TryAdd(page, 256L + (page.Count * 192L));
            foreach (DrawingCommand2D command in page.DirectCommands)
            {
                if (command.State.Precomputation is { } prepared)
                {
                    AddPrepared(prepared);
                }

                foreach (ClipElement2D clip in command.State.Clip.Elements)
                {
                    AddPath(clip.Path);
                }

                if (command is FillPathCommand2D fill)
                {
                    AddPath(fill.Path);
                }
                else if (command is StrokePathCommand2D stroke)
                {
                    AddPath(stroke.Path);
                }
                else if (command is ContentReferenceCommand2D reference)
                {
                    owners.TryAdd(reference.Instances, 128L + (reference.Instances.Count * 64L));
                    for (int i = 0; i < reference.Instances.Count; i++)
                    {
                        ContentReferenceCommand2D.Instance instance = reference.Instances[i];
                        if (instance.Prepared is { } content)
                        {
                            AddPrepared(content);
                        }

                        pending.Push(instance.Content);
                    }
                }
            }
        }

        return owners;

        void AddPrepared(PrecomputedDrawingContent2D content)
        {
            foreach ((object owner, long bytes) in content.Owners)
            {
                owners.TryAdd(owner, bytes);
            }
        }

        void AddPath(Path2D path) => owners.TryAdd(path, 128L + (path.Segments.Count * 32L));
    }
}
