using Lumyte.Build.Artifacts;
using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Checks Git-ordered lookup without duplicating artifact payloads or weakening input identity.</summary>
public sealed class CommitArtifactCatalogTests
{
    /// <summary>Ancestor order wins, while another input/configuration never matches.</summary>
    [Fact]
    public void FindsNearestAncestorOnlyForExactInput()
    {
        string root = Path.Combine(Path.GetTempPath(), "commit-artifacts-" + Guid.NewGuid().ToString("N"));
        try
        {
            var catalog = new CommitArtifactCatalog(root);
            string head = new('a', 40), parent = new('b', 40), oldest = new('c', 40);
            var action = new PlannedAction("build:a.csproj|Release", ActionKind.Build, "a.csproj", "Release", new string('d', 64), [], []) { OutputDirectories = ["bin/Release"] };
            catalog.Record(oldest, action);
            catalog.Record(parent, action);
            Assert.Equal(parent, catalog.Find([head, parent, oldest], action)!.Commit);
            Assert.Null(catalog.Find([head, parent, oldest], action with { InputKey = new string('e', 64) }));
            Assert.Null(catalog.Find([head, parent, oldest], action with { Id = "build:a.csproj|Debug", VariantKey = "Debug" }));
            Assert.False(Directory.Exists(Path.Combine(root, "entries")));
            Assert.Throws<InvalidDataException>(() => catalog.Find(["../outside"], action));
            Assert.Throws<InvalidDataException>(() => catalog.Record(head, action with { Kind = ActionKind.Verify }));
        }
        finally { if (Directory.Exists(root)) { Directory.Delete(root, true); } }
    }
    /// <summary>Recorded action metadata cannot redirect an exact-key lookup to another worker or project.</summary>
    [Theory]
    [InlineData("project")]
    [InlineData("variant")]
    [InlineData("worker")]
    [InlineData("kind")]
    public void RejectsTamperedActionIdentity(string field)
    {
        string root = Path.Combine(Path.GetTempPath(), "commit-artifacts-" + Guid.NewGuid().ToString("N"));
        try
        {
            var catalog = new CommitArtifactCatalog(root);
            string commit = new('a', 40);
            var action = new PlannedAction("build:a", ActionKind.Build, "a.csproj", "Release", new string('d', 64), [], []) { OutputDirectories = ["bin/Release"] };
            catalog.Record(commit, action);
            string path = Directory.GetFiles(Path.Combine(root, "commits"), "*.json", SearchOption.AllDirectories).Single();
            PlannedAction tampered = field switch
            {
                "project" => action with { ProjectPath = "other.csproj" },
                "variant" => action with { VariantKey = "Debug" },
                "worker" => action with { Worker = "Other" },
                _ => action with { Kind = ActionKind.Publish },
            };
            File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(new CommitArtifactRecord(1, commit, tampered)));
            Assert.Throws<InvalidDataException>(() => catalog.Find([commit], action));
        }
        finally { if (Directory.Exists(root)) { Directory.Delete(root, true); } }
    }

}
