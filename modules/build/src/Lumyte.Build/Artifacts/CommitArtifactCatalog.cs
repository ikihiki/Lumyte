using System.Text.Json;
using Lumyte.Build.Planning;

namespace Lumyte.Build.Artifacts;

/// <summary>A Git revision's reference to an existing artifact, without copying its payload.</summary>
public sealed record CommitArtifactRecord(int Schema, string Commit, PlannedAction Action);

/// <summary>Indexes shared artifact entries by Git revision and searches an explicit ancestor order.</summary>
/// <param name="cacheRoot">The shared artifact cache directory.</param>
public sealed class CommitArtifactCatalog(string cacheRoot)
{
    private readonly string _cache = Path.GetFullPath(cacheRoot);

    /// <summary>Validates a canonical SHA-1 or SHA-256 Git object identifier.</summary>
    public static void ValidateCommit(string commit)
    {
        if (commit.Length is not (40 or 64) || commit.Any(character => character is not (>= '0' and <= '9') and not (>= 'a' and <= 'f')))
        { throw new InvalidDataException("Invalid Git commit identity."); }
    }

    private string FilePath(string commit, PlannedAction action)
    {
        ValidateCommit(commit);
        ArtifactPaths.ValidateHash(action.InputKey);
        return ArtifactPaths.Resolve(_cache, "commits/" + commit + "/" + Fingerprint.Hash(action.Id + "\n" + action.InputKey) + ".json");
    }

    /// <summary>Records a successful non-test action; its existing entry remains the sole payload owner.</summary>
    public void Record(string commit, PlannedAction action)
    {
        if (action.Kind == ActionKind.Verify) { throw new InvalidDataException("Test execution results cannot be cached."); }
        string path = FilePath(commit, action);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(new CommitArtifactRecord(1, commit, action)));
            File.Move(temporary, path, true);
        }
        finally { if (File.Exists(temporary)) { File.Delete(temporary); } }
    }

    /// <summary>Finds an exact action/input match in caller-supplied newest-to-oldest ancestry order.</summary>
    public CommitArtifactRecord? Find(IEnumerable<string> commits, PlannedAction action)
    {
        foreach (string commit in commits.Distinct(StringComparer.Ordinal))
        {
            string path = FilePath(commit, action);
            if (!File.Exists(path)) { continue; }
            CommitArtifactRecord record;
            try { record = JsonSerializer.Deserialize<CommitArtifactRecord>(File.ReadAllText(path)) ?? throw new InvalidDataException("Empty commit artifact record."); }
            catch (JsonException error) { throw new InvalidDataException("Invalid commit artifact record.", error); }
            if (record.Schema != 1 || record.Commit != commit || record.Action is null || record.Action.Id != action.Id
                || record.Action.InputKey != action.InputKey || record.Action.Kind != action.Kind
                || record.Action.Worker != action.Worker || record.Action.ProjectPath != action.ProjectPath
                || record.Action.VariantKey != action.VariantKey || record.Action.Kind == ActionKind.Verify
                || !record.Action.OutputDirectories.SequenceEqual(action.OutputDirectories))
            { throw new InvalidDataException("Commit artifact record does not match the requested variant."); }
            return record;
        }
        return null;
    }
}
