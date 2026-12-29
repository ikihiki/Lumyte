using System.Collections.Immutable;
using System.Formats.Tar;
using Lumyte.Build.Modules;
using Lumyte.Build.Planning;
using EngineProcess = Lumyte.Build.Execution.ProcessRunner;

namespace Lumyte.Build.Hosting;

// Git is a Fallout hosting concern. The engine receives only source data and leases.
internal sealed class GitBuildSource(string repositoryRoot) : IRepositorySource, IRepositoryHistory
{
    private readonly string _root = Path.GetFullPath(repositoryRoot);

    public async Task<ImmutableArray<string>> ReadHistoryAsync(string headCommit, CancellationToken cancellationToken)
    {
        Artifacts.CommitArtifactCatalog.ValidateCommit(headCommit);
        string history = await GitAsync(cancellationToken, "rev-list", "--topo-order", headCommit, "--").ConfigureAwait(false);
        return history.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToImmutableArray();
    }

    public async Task<RepositorySnapshot> PrepareAsync(PlanningRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.BaseRef) || string.IsNullOrWhiteSpace(request.HeadRef))
        {
            throw new ArgumentException("Base and head refs are required.");
        }
        string head = await ResolveAsync(request.HeadRef, cancellationToken).ConfigureAwait(false);
        string current = await ResolveAsync("HEAD", cancellationToken).ConfigureAwait(false);
        if (request.IncludeWorkingTree && head != current)
        {
            throw new InvalidOperationException("Working tree can only be included for current HEAD");
        }
        string baseRef = await ResolveAsync(request.BaseRef, cancellationToken).ConfigureAwait(false);
        string baseline = (await GitAsync(cancellationToken, "merge-base", baseRef, head).ConfigureAwait(false)).Trim();
        var owned = new List<string>();
        try
        {
            string headDirectory = request.IncludeWorkingTree ? _root : await SnapshotAsync(head, owned, cancellationToken).ConfigureAwait(false);
            string baseDirectory = await SnapshotAsync(baseline, owned, cancellationToken).ConfigureAwait(false);
            var changed = Paths(await GitAsync(cancellationToken, "diff", "--name-only", "--no-renames", "-z", baseline, head, "--").ConfigureAwait(false)).ToHashSet(StringComparer.Ordinal);
            if (request.IncludeWorkingTree)
            {
                changed.UnionWith(Paths(await GitAsync(cancellationToken, "diff", "--name-only", "--no-renames", "-z", head, "--").ConfigureAwait(false)));
                changed.UnionWith(Paths(await GitAsync(cancellationToken, "ls-files", "--others", "--exclude-standard", "-z").ConfigureAwait(false)));
            }
            string inventory = request.IncludeWorkingTree
                ? await GitAsync(cancellationToken, "ls-files", "--cached", "--others", "--exclude-standard", "-z").ConfigureAwait(false)
                : await GitAsync(cancellationToken, "ls-tree", "-r", "--name-only", "-z", head, "--").ConfigureAwait(false);
            ImmutableArray<string> paths = Paths(inventory);
            if (request.IncludeWorkingTree)
            {
                // SDK globs can consume ignored source files too. Git's index is not a
                // complete compilation-input inventory for a working-tree build.
                ImmutableArray<string> workspace = WorkspacePaths();
                var indexed = paths.ToHashSet(StringComparer.Ordinal);
                changed.UnionWith(workspace.Where(path => !indexed.Contains(path)));
                paths = paths.Concat(workspace).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToImmutableArray();
            }
            cancellationToken.ThrowIfCancellationRequested();
            return new RepositorySnapshot(baseline, head, baseDirectory, headDirectory,
                changed.Order(StringComparer.Ordinal).ToImmutableArray(), paths, () =>
                {
                    Cleanup(owned);
                    return ValueTask.CompletedTask;
                });
        }
        catch (Exception error)
        {
            try { Cleanup(owned); }
            catch (Exception cleanup) { throw new AggregateException("Source preparation and cleanup failed.", error, cleanup); }
            throw;
        }
    }

    public async Task<RepositoryState> ReadStateAsync(CancellationToken cancellationToken)
    {
        if (!Directory.Exists(Path.Combine(_root, ".git")) && !File.Exists(Path.Combine(_root, ".git")))
        {
            return new RepositoryState(string.Empty, ModuleCatalog.Files(_root, "*").Select(path => Path.GetRelativePath(_root, path).Replace('\\', '/')).ToImmutableArray());
        }
        string head = await ResolveAsync("HEAD", cancellationToken).ConfigureAwait(false);
        string inventory = await GitAsync(cancellationToken, "ls-files", "--cached", "--others", "--exclude-standard", "-z").ConfigureAwait(false);
        return new RepositoryState(head, Paths(inventory).Concat(WorkspacePaths()).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToImmutableArray());
    }

    private ImmutableArray<string> WorkspacePaths() => ModuleCatalog.Files(_root, "*")
        .Select(path => Path.GetRelativePath(_root, path).Replace('\\', '/'))
        .Where(path => !ModuleCatalog.Excluded(path) && path is not ".fallout/build.schema.json" and not ".fallout/parameters.json").Order(StringComparer.Ordinal).ToImmutableArray();

    private async Task<string> ResolveAsync(string reference, CancellationToken token) =>
        (await GitAsync(token, "rev-parse", "--verify", "--end-of-options", reference + "^{commit}").ConfigureAwait(false)).Trim();

    private Task<string> GitAsync(CancellationToken token, params string[] arguments) =>
        EngineProcess.RunAsync("git", arguments, _root, token);

    private static ImmutableArray<string> Paths(string value) => value.Split('\0', StringSplitOptions.RemoveEmptyEntries)
        .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToImmutableArray();

    private async Task<string> SnapshotAsync(string commit, List<string> owned, CancellationToken token)
    {
        string directory = Path.Combine(Path.GetTempPath(), "lumyte-source-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        owned.Add(directory);
        string archive = Path.Combine(directory, "snapshot.tar");
        string tree = Path.Combine(directory, "tree");
        Directory.CreateDirectory(tree);
        await GitAsync(token, "archive", "--format=tar", "--output=" + archive, commit).ConfigureAwait(false);
        await TarFile.ExtractToDirectoryAsync(archive, tree, false, token).ConfigureAwait(false);
        File.Delete(archive);
        return tree;
    }

    private static void Cleanup(List<string> directories)
    {
        var failures = new List<Exception>();
        foreach (string directory in directories.AsEnumerable().Reverse())
        {
            try { if (Directory.Exists(directory)) { Directory.Delete(directory, true); } }
            catch (Exception error) { failures.Add(error); }
        }
        if (failures.Count > 0) { throw new AggregateException("Source snapshot cleanup failed.", failures); }
    }
}
