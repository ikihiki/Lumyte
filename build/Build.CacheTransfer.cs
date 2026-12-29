using System.Collections.Immutable;
using System.Text.Json;
using Fallout.Common;
using Lumyte.Build.Artifacts;
using Lumyte.Build.Planning;

namespace Lumyte.Build;

internal sealed record BuildCacheRoot(string ActionId, ImmutableArray<string> Categories, string? RuntimeOutput);

internal sealed record BuildCacheSnapshot(BuildPlan Plan, ImmutableArray<BuildCacheRoot> Roots, ImmutableArray<InputFile> Sources);

internal sealed partial class Build
{
    [Parameter("Existing build-entry transfer to import before restoring selected SDK outputs.")]
    public string? BuildCacheBundle { get; set; }

    private Target ExportBuildCache => definition => definition.Executes(() => WithPlanCancellationAsync(async token =>
    {
        string[] projects = await SelectSdkCacheProjectsAsync(token).ConfigureAwait(false);
        (BuildPlan Plan, IReadOnlyDictionary<string, PlannedAction> Roots) prepared = await PrepareCachedProjectsAsync(projects, RunProperties, NoBuild, token).ConfigureAwait(false);
        ImmutableArray<string> ids = RunSelection.Prerequisites(prepared.Plan, prepared.Roots.Values.Select(action => action.Id));
        var categories = prepared.Plan.Actions.Where(action => action.Kind == ActionKind.Verify)
            .GroupBy(action => action.ProjectPath).ToDictionary(group => group.Key, group => group.First().Category, StringComparer.Ordinal);
        BuildPlan plan = prepared.Plan with
        {
            Actions = prepared.Plan.Actions.Where(action => ids.Contains(action.Id))
            .Select(action => action with { Category = categories.GetValueOrDefault(action.ProjectPath) }).ToImmutableArray()
        };
        if (plan.Actions.Any(action => action.Kind is not (ActionKind.Build or ActionKind.Reuse)))
        { throw new InvalidDataException("A build transfer contains only producer outputs, never test results."); }
        var planSources = plan.Inputs.Where(input => IsTransferSource(input.Path)).ToImmutableArray();
        RepositoryState source = await new Hosting.GitBuildSource(RepositoryDirectory).ReadStateAsync(token).ConfigureAwait(false);
        foreach (InputFile input in planSources)
        {
            if (Fingerprint.Capture(RepositoryDirectory, [input.Path])[0].ContentHash != input.ContentHash)
            { throw new InvalidDataException("Build transfer source changed after compilation: " + input.Path); }
        }
        ImmutableArray<InputFile> inputs = Fingerprint.Capture(RepositoryDirectory,
            source.Inventory.Where(IsTransferSource).Concat(planSources.Select(input => input.Path)).Distinct(StringComparer.Ordinal));
        async Task ValidateExportSourceAsync()
        {
            RepositoryState current = await new Hosting.GitBuildSource(RepositoryDirectory).ReadStateAsync(token).ConfigureAwait(false);
            ImmutableArray<InputFile> actual = Fingerprint.Capture(RepositoryDirectory,
                current.Inventory.Where(IsTransferSource).Concat(inputs.Select(input => input.Path)).Distinct(StringComparer.Ordinal));
            if (current.HeadCommit != plan.HeadCommit || Fingerprint.Compute(actual) != Fingerprint.Compute(inputs))
            { throw new InvalidDataException("Build transfer source changed after compilation."); }
        }
        await ValidateExportSourceAsync().ConfigureAwait(false);
        var snapshot = new BuildCacheSnapshot(plan, prepared.Roots.Values.Select(action =>
            _sdkCacheScopes.TryGetValue(action.ProjectPath, out (HashSet<string> Categories, string? RuntimeOutput) scope)
                ? new BuildCacheRoot(action.Id, scope.Categories.Order(StringComparer.Ordinal).ToImmutableArray(), scope.RuntimeOutput)
                : new BuildCacheRoot(action.Id, action.Category is null ? [] : [action.Category], null)).ToImmutableArray(), inputs);
        string metadata = Path.Combine(ArtifactRoot, "plans/build-cache-transfer.json");
        Directory.CreateDirectory(Path.GetDirectoryName(metadata)!);
        await File.WriteAllTextAsync(metadata, JsonSerializer.Serialize(snapshot), token).ConfigureAwait(false);
        string cache = Path.GetFullPath(ArtifactCache ?? "artifacts/build/cache", RepositoryDirectory);
        string destination = Path.GetFullPath(Output ?? "artifacts/build-transfer", RepositoryDirectory);
        var metadataFiles = new Dictionary<string, string>(StringComparer.Ordinal) { ["plan.json"] = metadata };
        void AddDirectory(string prefix, string directory)
        {
            foreach (string file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            { metadataFiles.Add(prefix + "/" + Path.GetRelativePath(directory, file).Replace('\\', '/'), file); }
        }
        AddDirectory("client", Path.GetDirectoryName(typeof(Build).Assembly.Location)!);
        if (OperatingSystem.IsLinux() && snapshot.Roots.Any(root => root.Categories.IsEmpty || root.Categories.Any(category => category != "Cpu")))
        {
            string dxc = Path.Combine(Environment.GetEnvironmentVariable("LUMYTE_ENV_ROOT") ?? Path.Combine(ArtifactRoot, "dev-env"), "dxc");
            if (Directory.Exists(Path.Combine(dxc, "lib")))
            {
                AddDirectory("runtime/dxc/lib", Path.Combine(dxc, "lib"));
                foreach (string name in new[] { "LICENSE.TXT", "provenance.json" })
                { if (File.Exists(Path.Combine(dxc, name))) { metadataFiles.Add("runtime/dxc/" + name, Path.Combine(dxc, name)); } }
            }
        }
        ArtifactBundle.Export(RepositoryDirectory, cache, destination, plan.HeadCommit,
            plan.Actions.Select(action => new ArtifactEntry(action.InputKey, action.OutputDirectories.ToArray())), metadataFiles);
        await ValidateExportSourceAsync().ConfigureAwait(false);
        Console.WriteLine($"Transferred {plan.Actions.Select(action => action.InputKey).Distinct().Count()} existing build entries; no deployment entries created.");
    }));

    private static bool IsTransferSource(string path) => path is not ".fallout/build.schema.json" and not ".fallout/parameters.json"
        && !path.Split('/').Any(part => part is "bin" or "obj" or "artifacts" or ".git" or "node_modules" or "target" or "__pycache__" or ".pytest_cache" or ".mypy_cache" or ".ruff_cache")
        && !path.StartsWith(".fallout/temp/", StringComparison.Ordinal) && !path.EndsWith(".pyc", StringComparison.OrdinalIgnoreCase);

    private async Task RestoreTransferredBuildCacheAsync(CancellationToken token)
    {
        string bundle = Path.GetFullPath(BuildCacheBundle!, RepositoryDirectory);
        var source = new Hosting.GitBuildSource(RepositoryDirectory);
        RepositoryState state = await source.ReadStateAsync(token).ConfigureAwait(false);
        ArtifactBundleManifest manifest = ArtifactBundle.Read(RepositoryDirectory, bundle, state.HeadCommit, verifyEntries: false);
        if (!manifest.Metadata.ContainsKey("plan.json")) { throw new InvalidDataException("Build transfer requires a project plan."); }
        BuildCacheSnapshot snapshot = JsonSerializer.Deserialize<BuildCacheSnapshot>(await File.ReadAllTextAsync(
            ArtifactPaths.Resolve(bundle, "metadata/plan.json"), token).ConfigureAwait(false)) ?? throw new InvalidDataException("Empty build transfer plan.");
        if (snapshot.Plan is null || snapshot.Sources.IsDefault) { throw new InvalidDataException("Missing build-transfer source plan."); }
        foreach (InputFile input in snapshot.Sources.Concat(snapshot.Plan.Inputs))
        {
            _ = ArtifactPaths.Resolve(RepositoryDirectory, input.Path);
            if (input.ContentHash is not null) { ArtifactPaths.ValidateHash(input.ContentHash); }
        }
        BuildPlan plan = snapshot.Plan with { RepositoryRoot = RepositoryDirectory };
        if (plan.SchemaVersion != 1 || plan.HeadCommit != manifest.SourceCommit || plan.RequiresReplanning
            || snapshot.Roots.IsDefaultOrEmpty || snapshot.Sources.IsDefault
            || plan.Inputs.Where(input => IsTransferSource(input.Path)).Any(input => !snapshot.Sources.Contains(input)))
        { throw new InvalidDataException("Invalid build transfer plan."); }
        if (ExplicitArgument("--configuration") && Configuration != plan.Configuration || ExplicitArgument("--runtime") && Runtime != plan.Runtime)
        { throw new ArgumentException("Build transfer configuration/runtime differs from the request."); }
        async Task ValidateSourceAsync()
        {
            RepositoryState current = await source.ReadStateAsync(token).ConfigureAwait(false);
            if (current.HeadCommit != manifest.SourceCommit || Fingerprint.Compute(Fingerprint.Capture(RepositoryDirectory, current.Inventory.Where(IsTransferSource)
                    .Concat(snapshot.Sources.Select(input => input.Path)).Distinct(StringComparer.Ordinal))) != Fingerprint.Compute(snapshot.Sources))
            { throw new InvalidDataException("Build transfer source changed; prepare a matching artifact."); }
        }
        await ValidateSourceAsync().ConfigureAwait(false);
        string version = (await Execution.ProcessRunner.RunAsync(DotNetExecutable, ["--version"], RepositoryDirectory, token).ConfigureAwait(false)).Trim();
        if (version != plan.ToolchainFingerprint) { throw new InvalidDataException("Build transfer SDK differs from the installed SDK."); }
        var actions = plan.Actions.ToDictionary(action => action.Id, StringComparer.Ordinal);
        Dictionary<string, ArtifactEntry> entries = manifest.Entries.ToDictionary(entry => entry.Key, StringComparer.Ordinal);
        foreach (PlannedAction action in plan.Actions)
        {
            _ = ArtifactPaths.Resolve(RepositoryDirectory, action.ProjectPath);
            foreach (string name in action.Properties.Keys)
            {
                if (string.IsNullOrEmpty(name) || name.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '_')
                    || new[] { "CustomBeforeMicrosoftCommonTargets", "CustomAfterMicrosoftCommonTargets", "DirectoryBuildPropsPath", "DirectoryBuildTargetsPath", "LumyteBuildCacheAssembly" }.Contains(name, StringComparer.OrdinalIgnoreCase))
                { throw new InvalidDataException("Reserved or invalid build-transfer property: " + name); }
            }
            if (action.Kind is not (ActionKind.Build or ActionKind.Reuse) || !entries.TryGetValue(action.InputKey, out ArtifactEntry? entry)
                || !action.OutputDirectories.Order(StringComparer.Ordinal).SequenceEqual(entry.Directories.Order(StringComparer.Ordinal))
                || action.OutputDirectories.Any(directory => !directory.StartsWith("artifacts/", StringComparison.Ordinal)))
            { throw new InvalidDataException("Build transfer action does not match the verified entry inventory."); }
        }
        PlannedAction[] roots = snapshot.Roots.Select(root => actions.TryGetValue(root.ActionId, out PlannedAction? action) && action.Worker == "MSBuild"
            ? action : throw new InvalidDataException("Missing managed build-transfer root.")).ToArray();
        string[] categories = (Categories ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        RunCandidate[] candidates = snapshot.Roots.SelectMany(root => root.Categories.IsDefaultOrEmpty
            ? new[] { new RunCandidate(actions[root.ActionId].ProjectPath, "") }
            : root.Categories.Select(category => new RunCandidate(actions[root.ActionId].ProjectPath, category))).ToArray();
        ImmutableArray<RunCandidate> selected = RunSelection.Select(candidates, categories, SelectedProjectPatterns());
        if (selected.IsEmpty) { throw new ArgumentException("No transferred projects match the requested selection."); }
        var selectedPaths = selected.Select(candidate => candidate.ProjectPath).ToHashSet(StringComparer.Ordinal);
        roots = roots.Where(action => selectedPaths.Contains(action.ProjectPath)).ToArray();
        ImmutableArray<string> closure = RunSelection.Prerequisites(plan, roots.Select(action => action.Id));
        string cache = Path.GetFullPath(ArtifactCache ?? "artifacts/build/cache", RepositoryDirectory);
        using IDisposable lease = await new ArtifactStore(RepositoryDirectory, cache).AcquireAsync(token).ConfigureAwait(false);
        _ = ArtifactBundle.Import(RepositoryDirectory, bundle, cache, state.HeadCommit, closure.Select(id => actions[id].InputKey).ToHashSet(StringComparer.Ordinal));
        var store = new ArtifactStore(RepositoryDirectory, cache);
        var catalog = new CommitArtifactCatalog(cache);
        foreach (string id in closure)
        {
            PlannedAction action = actions[id];
            if (!store.TryRestore(action.InputKey, action.OutputDirectories, out _))
            { throw new InvalidDataException("Build transfer entry is missing: " + action.ProjectPath); }
            catalog.Record(manifest.SourceCommit, action);
        }
        if (manifest.Metadata.Keys.Any(name => name.StartsWith("runtime/dxc/", StringComparison.Ordinal)))
        {
            string runtime = ArtifactPaths.Resolve(RepositoryDirectory, "artifacts/dev-env/dxc");
            ArtifactBundle.CopyDirectory(ArtifactPaths.Resolve(bundle, "metadata/runtime/dxc"), runtime);
        }
        await MaterializeSdkProjectsAsync(plan, roots, token, snapshot.Roots.Where(root => root.RuntimeOutput is not null)
            .ToDictionary(root => root.ActionId, root => root.RuntimeOutput!, StringComparer.Ordinal), cachedNativeResults: true).ConfigureAwait(false);
        await ValidateSourceAsync().ConfigureAwait(false);
    }
}
