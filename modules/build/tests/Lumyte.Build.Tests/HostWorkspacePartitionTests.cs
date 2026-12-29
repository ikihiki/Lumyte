using System.Xml.Linq;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Every explicit project belongs to exactly one deterministic host workspace shard.</summary>
public sealed class HostWorkspacePartitionTests
{
    /// <summary>Reordered projects and duplicate folder entries never omit or duplicate a project between shards.</summary>
    [Fact]
    public void ShardsAreDisjointExhaustiveAndIndependentOfSourceOrder()
    {
        string[] paths = Enumerable.Range(0, 19).Select(index => "src/P" + index.ToString("D2", System.Globalization.CultureInfo.InvariantCulture) + "/P.csproj").ToArray();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int index = 0; index < 4; index++)
        {
            XDocument Make(IEnumerable<string> input) => new(new XElement("Solution", new XElement("Folder", new XAttribute("Name", "/src/"),
                input.Append(paths[0]).Select(path => new XElement("Project", new XAttribute("Path", path))))));
            XDocument original = Make(paths), reordered = Make(paths.Reverse());
            (int Total, int Selected) result = HostWorkspacePartition.Apply(original, index, 4);
            HostWorkspacePartition.Apply(reordered, index, 4);
            string[] selected = original.Descendants("Project").Select(element => element.Attribute("Path")!.Value).Distinct().Order(StringComparer.Ordinal).ToArray();
            Assert.Equal(paths.Length, result.Total);
            Assert.Equal(selected.Length, result.Selected);
            Assert.Equal(selected, reordered.Descendants("Project").Select(element => element.Attribute("Path")!.Value).Distinct().Order(StringComparer.Ordinal));
            Assert.All(selected, path => Assert.True(seen.Add(path), "Project assigned to multiple shards: " + path));
        }
        Assert.Equal(paths.Order(StringComparer.Ordinal), seen.Order(StringComparer.Ordinal));
    }

    /// <summary>The default preserves the full workspace; invalid or empty partitions fail closed.</summary>
    [Fact]
    public void DefaultKeepsAllProjectsAndInvalidShardsAreRejected()
    {
        XDocument Make() => XDocument.Parse("<Solution><Project Path='A.csproj'/><Project Path='B.csproj'/></Solution>");
        XDocument all = Make();
        Assert.Equal((2, 2), HostWorkspacePartition.Apply(all, 0, 1));
        Assert.Equal(2, all.Descendants("Project").Count());
        Assert.Throws<ArgumentOutOfRangeException>(() => HostWorkspacePartition.Apply(Make(), 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => HostWorkspacePartition.Apply(Make(), 0, 33));
        Assert.Throws<ArgumentOutOfRangeException>(() => HostWorkspacePartition.Apply(Make(), -1, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => HostWorkspacePartition.Apply(Make(), 2, 2));
        Assert.Throws<InvalidDataException>(() => HostWorkspacePartition.Apply(Make(), 2, 3));
    }
}
