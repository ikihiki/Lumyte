using System.Xml.Linq;

namespace Lumyte.Build;

/// <summary>Partitions every explicit host workspace project without changing reference closure semantics.</summary>
internal static class HostWorkspacePartition
{
    internal static (int Total, int Selected) Apply(XDocument document, int index, int count)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, 32);
        if (index < 0 || index >= count) { throw new ArgumentOutOfRangeException(nameof(index)); }
        IGrouping<string, XElement>[] projects = document.Descendants("Project").Where(element => element.Attribute("Path") is not null)
            .GroupBy(element => element.Attribute("Path")!.Value, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal).ToArray();
        if (projects.Length == 0) { throw new InvalidDataException("The host workspace contains no project roots."); }
        int selected = 0;
        for (int position = 0; position < projects.Length; position++)
        {
            if (position % count == index) { selected++; }
            else { foreach (XElement project in projects[position]) { project.Remove(); } }
        }
        if (selected == 0) { throw new InvalidDataException("The selected host workspace shard is empty."); }
        return (projects.Length, selected);
    }
}
