namespace Lumyte.Graphics.Drawing2D;

internal static class DrawingContentGraph2D
{
    internal static IEnumerable<DrawList2D> Sources(IEnumerable<DrawList2D> roots)
    {
        var seen = new HashSet<DrawList2D>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<DrawList2D>(roots);
        while (stack.TryPop(out DrawList2D? content))
        {
            if (!seen.Add(content))
            {
                continue;
            }

            yield return content;
            foreach (DrawList2D resourceSource in content.RetainedResourceSources)
            {
                stack.Push(resourceSource);
            }

            foreach (ContentReferenceCommand2D reference in content.DirectCommands.OfType<ContentReferenceCommand2D>())
            {
                foreach (ContentReferenceCommand2D.Instance instance in reference.Instances)
                {
                    stack.Push(instance.Content);
                }
            }
        }
    }
}
