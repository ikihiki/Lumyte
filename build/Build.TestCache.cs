using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Text.Json;
using Fallout.Common;
using Lumyte.Build.Artifacts;
using Lumyte.Build.Native;
using Lumyte.Build.Planning;
using Lumyte.Build.Stages;

namespace Lumyte.Build;

internal sealed partial class Build
{
    [Parameter("Test cache transport directory; required for RestoreTestCache.")]
    public string? TestCacheBundle { get; set; }

    [Parameter("Optional exact producer commit required by RestoreTestCache.")]
    public string? ExpectedCacheCommit { get; set; }

    [Parameter("Test category to select from the common bundle during RestoreTestCache.")]
    public string? ExpectedCacheCategory { get; set; }

    [Parameter("Comma-separated test selections included in the common bundle.")]
    public string TestCacheCategories { get; set; } = "Cpu,Integration,Gpu";

    private Target ExportTestCache => definition => definition.Executes(() => ExportTestCachesAsync(
        TestCacheCategories.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)));
    private Target RestoreTestCache => definition => definition.Executes(() =>
    {
        if (TestCacheBundle is null) { throw new ArgumentException("RestoreTestCache requires --test-cache-bundle."); }
        TestCacheManifest manifest = Artifacts.TestCacheBundle.Restore(RepositoryDirectory,
            Path.GetFullPath(TestCacheBundle, RepositoryDirectory), ExpectedCacheCommit, ExpectedCacheCategory);
        MaterializeTestCacheMetadata(manifest.Category);
    });

    private async Task ExportTestCachesAsync(IReadOnlyList<string> categories, IReadOnlySet<string>? selectedProjects = null)
    {
        if (BuildPlanFile is not null) { throw new ArgumentException("Test cache export requires authoritative category discovery, not --build-plan-file."); }
        if (categories.Count == 0 || categories.Distinct(StringComparer.Ordinal).Count() != categories.Count
            || categories.Any(category => category is not ("Cpu" or "Integration" or "Gpu")))
        { throw new ArgumentException("Select distinct supported test categories."); }
        string expectedOutput = categories.Count == 1 ? "artifacts/test-publish/" + categories[0] : "artifacts/test-publish";
        if (Output is not null && Path.TrimEndingDirectorySeparator(Path.GetFullPath(Output, RepositoryDirectory)) != ArtifactPaths.Resolve(RepositoryDirectory, expectedOutput))
        { throw new ArgumentException("Test transport output must use " + expectedOutput); }
        var discovery = new Dictionary<string, JsonElement[]>(StringComparer.Ordinal);
        foreach (string category in categories)
        {
            var query = new List<string> { "msbuild", Path.Combine(RepositoryDirectory, "tests/Categories/Test" + category + ".proj"), "-nologo", "-target:CollectProjects", "-getItem:ProjectReference", "-p:Configuration=" + Configuration };
            if (GpuBackend is not null) { query.Add("-p:GpuBackend=" + GpuBackend); }
            if (Runtime is not null) { query.Add("-p:RuntimeIdentifier=" + Runtime); }
            if (Project is not null) { query.Add("-p:TestProjectPattern=" + ResolveTestCategoryProject(category)); }
            using var data = JsonDocument.Parse(await DotNetAsync(query.ToArray()).ConfigureAwait(false));
            JsonElement[] items = data.RootElement.GetProperty("Items").GetProperty("ProjectReference").EnumerateArray()
                .Where(item => selectedProjects is null || item.GetProperty("TestAssembly").GetString() != "true"
                    || selectedProjects.Contains(Path.GetRelativePath(RepositoryDirectory, item.GetProperty("FullPath").GetString()!).Replace('\\', '/')))
                .Select(item => item.Clone()).ToArray();
            if (!items.Any(item => item.GetProperty("TestAssembly").GetString() == "true")) { throw new InvalidDataException("No selected test assemblies for " + category); }
            string[] publications = items.Select(item => item.GetProperty("Publication").GetString()!).ToArray();
            if (publications.Distinct(StringComparer.OrdinalIgnoreCase).Count() != publications.Length) { throw new InvalidDataException("Duplicate category publication destination: " + category); }
            foreach (string publication in publications) { ArtifactPaths.Resolve(RepositoryDirectory, "artifacts/test-publish/" + category + "/" + publication); }
            discovery.Add(category, items);
        }
        string[] projects = discovery.Values.SelectMany(items => items).Select(item => item.GetProperty("FullPath").GetString()!).Distinct(StringComparer.Ordinal).ToArray();
        (BuildPlan Plan, IReadOnlyDictionary<string, PlannedAction> Roots) prepared = await PrepareCachedProjectsAsync(projects, null, NoBuild, CancellationToken.None).ConfigureAwait(false);
        var scopes = new Dictionary<string, BuildPlan>(StringComparer.Ordinal);
        var publishItems = new Dictionary<string, JsonElement[]>(StringComparer.Ordinal);
        var worker = new Execution.MSBuildWorker(RepositoryDirectory, DotNetExecutable);
        Task<(IReadOnlyList<string> Arguments, IReadOnlyDictionary<string, string> Environment)> InvocationAsync(PlannedAction action)
            => worker.PrepareInvocationAsync(prepared.Plan, action, CancellationToken.None);
        async Task<string> TargetAsync(PlannedAction action)
        {
            (IReadOnlyList<string> Arguments, IReadOnlyDictionary<string, string> Environment) invocation = await InvocationAsync(action).ConfigureAwait(false);
            string target = (await Execution.ProcessRunner.RunAsync(DotNetExecutable, new[] { "msbuild" }.Concat(invocation.Arguments)
                .Concat(["-nologo", "-getProperty:TargetPath"]), RepositoryDirectory, CancellationToken.None, invocation.Environment).ConfigureAwait(false)).Trim();
            target = Path.GetFullPath(target, RepositoryDirectory);
            if (!File.Exists(target) || !action.OutputDirectories.Any(directory => target.StartsWith(Path.GetFullPath(directory, RepositoryDirectory) + Path.DirectorySeparatorChar, StringComparison.Ordinal)))
            { throw new InvalidDataException("Prepared managed entry point is missing or outside its output inventory: " + action.ProjectPath); }
            return target;
        }
        (BuildPlan Plan, PlannedAction Root) PreparedRoot(string project)
        {
            string relative = Path.GetRelativePath(RepositoryDirectory, project).Replace('\\', '/');
            PlannedAction root = prepared.Roots[relative];
            if (!scopes.TryGetValue(root.Id, out BuildPlan? scope))
            {
                var actions = prepared.Plan.Actions.ToDictionary(action => action.Id, StringComparer.Ordinal);
                var selected = new HashSet<string>(StringComparer.Ordinal);
                void Visit(string id)
                {
                    if (!selected.Add(id)) { return; }
                    foreach (string dependency in actions[id].PrerequisiteIds) { Visit(dependency); }
                }
                Visit(root.Id);
                scope = prepared.Plan with { Actions = prepared.Plan.Actions.Where(action => selected.Contains(action.Id)).ToImmutableArray() };
                scopes.Add(root.Id, scope);
            }
            return (scope, root);
        }
        async Task<JsonElement[]> PublishItemsAsync(BuildPlan plan, PlannedAction action)
        {
            string identity = action.Id + "\n" + action.InputKey;
            if (publishItems.TryGetValue(identity, out JsonElement[]? items)) { return items; }
            (IReadOnlyList<string> Arguments, IReadOnlyDictionary<string, string> Environment) invocation = await InvocationAsync(action).ConfigureAwait(false);
            string json = await Execution.ProcessRunner.RunAsync(DotNetExecutable, new[] { "msbuild" }.Concat(invocation.Arguments)
                .Concat(["-nologo", "-target:AssignTargetPaths", "-getItem:ContentWithTargetPath,_NoneWithTargetPath"]), RepositoryDirectory, CancellationToken.None, invocation.Environment).ConfigureAwait(false);
            using var data = JsonDocument.Parse(json);
            items = data.RootElement.GetProperty("Items").EnumerateObject().SelectMany(group => group.Value.EnumerateArray()).Select(item => item.Clone()).ToArray();
            publishItems.Add(identity, items);
            return items;
        }
        foreach (string category in categories)
        {
            string? bundle = TestCacheBundle;
            await ExportPreparedTestCacheAsync(category, discovery[category], PreparedRoot, TargetAsync, PublishItemsAsync, bundle).ConfigureAwait(false);
        }
        await CreatePlanExecutor().ExecuteAsync(prepared.Plan, [], CancellationToken.None).ConfigureAwait(false);
    }

    private async Task ExportPreparedTestCacheAsync(string category, IReadOnlyList<JsonElement> projects,
        Func<string, (BuildPlan Plan, PlannedAction Root)> preparedRoot, Func<PlannedAction, Task<string>> targetPath,
        Func<BuildPlan, PlannedAction, Task<JsonElement[]>> publishItems, string? transportBundle)
    {
        string relativeRoot = "artifacts/test-publish/" + category;
        string cacheRoot = Path.GetFullPath(ArtifactCache ?? "artifacts/build/cache", RepositoryDirectory);
        var cache = new BuildStageCache(RepositoryDirectory, cacheRoot);
        string categoryProject = "tests/Categories/Test" + category + ".proj";
        var entries = new List<TestCacheEntry>();
        var assemblies = new List<string>();
        var names = new List<string>();
        foreach (JsonElement item in projects)
        {
            string project = item.GetProperty("FullPath").GetString()!;
            string publication = item.GetProperty("Publication").GetString()!;
            string output = relativeRoot + "/" + publication;
            string destination = ArtifactPaths.Resolve(RepositoryDirectory, output);
            (BuildPlan Plan, PlannedAction Root) prepared = preparedRoot(project);
            string target = await targetPath(prepared.Root).ConfigureAwait(false);
            string source = Path.GetDirectoryName(target)!;
            var content = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var projections = new List<string>();
            var inventory = Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories)
                .ToDictionary(file => Path.GetRelativePath(source, file).Replace('\\', '/'), file => file, StringComparer.OrdinalIgnoreCase);
            void AddProjection(string relative, string file, string provenance)
            {
                ArtifactPaths.Resolve(destination, relative);
                if (!File.Exists(file) || (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
                { throw new InvalidDataException("Missing or linked deployment source: " + provenance); }
                if (inventory.Keys.Any(path => path.StartsWith(relative + "/", StringComparison.OrdinalIgnoreCase)
                    || relative.StartsWith(path + "/", StringComparison.OrdinalIgnoreCase)))
                { throw new InvalidDataException("Deployment file/directory collision: " + relative); }
                if (inventory.TryGetValue(relative, out string? prior) && prior != file)
                {
                    bool same = File.ReadAllBytes(prior).AsSpan().SequenceEqual(File.ReadAllBytes(file))
                        && (OperatingSystem.IsWindows() || File.GetUnixFileMode(prior) == File.GetUnixFileMode(file));
                    if (!same) { throw new InvalidDataException("Deployment destination collision: " + relative + " (" + provenance + ")"); }
                }
                inventory[relative] = file;
                if (content.TryGetValue(relative, out string? previous) && previous != file)
                { throw new InvalidDataException("Conflicting deployment provenance: " + relative); }
                content[relative] = file;
                projections.Add(provenance + "=" + relative + "=" + Path.GetRelativePath(RepositoryDirectory, file).Replace('\\', '/'));
            }
            IReadOnlyList<PlannedAction> deployment = Execution.NativeDeployment.ManagedClosure(prepared.Plan, prepared.Root);
            foreach (PlannedAction action in deployment.Where(action => action.Payload is not null))
            {
                NativeBuildDefinition[] definitions = JsonSerializer.Deserialize<NativeBuildDefinition[]>(action.Payload!)
                    ?? throw new InvalidDataException("Invalid native deployment inventory");
                foreach (NativeBuildDefinition definition in definitions)
                {
                    NativeBuildResult result = NativeBuildWorker.ReadResult(NativeBuildWorker.Rebase(definition, RepositoryDirectory));
                    foreach (NativeResolvedOutput native in result.Outputs.Where(native => native.Present && native.Usage.Contains("Publish")))
                    {
                        string file = ArtifactPaths.Resolve(RepositoryDirectory, Path.GetRelativePath(RepositoryDirectory, native.Path!).Replace('\\', '/'));
                        AddProjection((native.Destination ?? Path.GetFileName(file)).Replace('\\', '/'), file,
                            action.Id + ":" + native.Origin + ":" + string.Join(",", native.Usage));
                    }
                }
            }
            foreach (PlannedAction action in deployment)
            {
                foreach (JsonElement asset in await publishItems(prepared.Plan, action).ConfigureAwait(false))
                {
                    if (!asset.TryGetProperty("CopyToPublishDirectory", out JsonElement copy)
                        || copy.GetString() is not ("Always" or "PreserveNewest" or "IfDifferent")) { continue; }
                    string assetPath = asset.GetProperty("FullPath").GetString()!;
                    string assetTarget = asset.GetProperty("TargetPath").GetString()!.Replace('\\', '/');
                    AddProjection(assetTarget, assetPath, action.Id + ":Content");
                }
            }
            var stage = new CachedBuildStage("test-deployment-v1:" + prepared.Root.ProjectPath,
                [typeof(Build).Assembly.Location, .. content.Values], [output], new Dictionary<string, string>
                {
                    ["Category"] = category,
                    ["Content"] = JsonSerializer.Serialize(content.OrderBy(pair => pair.Key, StringComparer.Ordinal)),
                    ["Projection"] = string.Join("\n", projections.Order(StringComparer.Ordinal)),
                    ["Prerequisites"] = string.Join("\n", prepared.Plan.Actions.Where(a => a.Kind == ActionKind.Build).OrderBy(a => a.Id, StringComparer.Ordinal).Select(a => a.Id + "=" + a.InputKey))
                })
            { ToolDirectories = [source] };
            await cache.ExecuteAsync(stage, _ =>
            {
                if (Directory.Exists(destination)) { Directory.Delete(destination, true); }
                Artifacts.TestCacheBundle.CopyDirectory(source, destination);
                foreach ((string relative, string file) in content)
                {
                    string assetDestination = ArtifactPaths.Resolve(destination, relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(assetDestination)!);
                    File.Copy(file, assetDestination, true);
                    if (!OperatingSystem.IsWindows()) { File.SetUnixFileMode(assetDestination, File.GetUnixFileMode(file)); }
                }
                return Task.CompletedTask;
            }).ConfigureAwait(false);
            entries.Add(new(cache.GetKey(stage), [output]));
            if (item.GetProperty("TestAssembly").GetString() == "true")
            {
                names.Add(Path.GetFileNameWithoutExtension(project));
                assemblies.Add(output + "/" + Path.GetFileName(target));
            }
        }
        if (names.Count == 0) { throw new InvalidDataException("No selected test assemblies"); }
        string metadata = "artifacts/test-cache-metadata/" + category;
        string metadataRoot = ArtifactPaths.Resolve(RepositoryDirectory, metadata);
        string dxc = Path.Combine(ArtifactRoot, "dev-env", "dxc");
        var metadataStage = new CachedBuildStage("test-metadata-v1:" + category,
            [typeof(Build).Assembly.Location, categoryProject, "tests/Categories/TestCategory.targets"], [metadata],
            new Dictionary<string, string> { ["Projects"] = string.Join("\n", names) })
        { ToolDirectories = OperatingSystem.IsLinux() && category != "Cpu" && Directory.Exists(dxc) ? [dxc] : [] };
        await cache.ExecuteAsync(metadataStage, async _ =>
        {
            if (Directory.Exists(metadataRoot)) { Directory.Delete(metadataRoot, true); }
            Directory.CreateDirectory(Path.Combine(metadataRoot, "_runner"));
            foreach (string file in new[] { categoryProject, "tests/Categories/TestCategory.targets" })
            { File.Copy(Path.Combine(RepositoryDirectory, file), Path.Combine(metadataRoot, "_runner", Path.GetFileName(file)), true); }
            await File.WriteAllLinesAsync(Path.Combine(metadataRoot, "projects.txt"), names).ConfigureAwait(false);
            if (metadataStage.ToolDirectories.Count != 0)
            { Artifacts.TestCacheBundle.CopyDirectory(dxc, Path.Combine(metadataRoot, "_runtime", "dxc")); }
        }).ConfigureAwait(false);
        entries.Add(new(cache.GetKey(metadataStage), [metadata]));
        string commit = (await DotNetGitCommitAsync().ConfigureAwait(false)).Trim();
        string fingerprint = Artifacts.TestCacheBundle.EntriesFingerprint(entries);
        var manifest = new TestCacheManifest(1, RuntimeInformation.RuntimeIdentifier, commit, fingerprint, category, entries.ToArray(), assemblies.ToArray());
        string bundle = Path.GetFullPath(transportBundle ?? "artifacts/test-cache", RepositoryDirectory);
        Artifacts.TestCacheBundle.Export(RepositoryDirectory, cacheRoot, bundle, manifest);
        string client = Path.Combine(bundle, "client");
        if (Directory.Exists(client)) { Directory.Delete(client, true); }
        Artifacts.TestCacheBundle.CopyDirectory(Path.GetDirectoryName(typeof(Build).Assembly.Location)!, client);
        MaterializeTestCacheMetadata(category);
    }

    private Task<string> DotNetGitCommitAsync() => Execution.ProcessRunner.RunAsync("git", ["rev-parse", "HEAD"], RepositoryDirectory, CancellationToken.None);

    private void MaterializeTestCacheMetadata(string category)
    {
        string source = ArtifactPaths.Resolve(RepositoryDirectory, "artifacts/test-cache-metadata/" + category);
        string destination = ArtifactPaths.Resolve(RepositoryDirectory, "artifacts/test-publish/" + category);
        foreach (string directory in new[] { "_runner", "_runtime" })
        {
            string target = Path.Combine(destination, directory);
            if (Directory.Exists(target)) { Directory.Delete(target, true); }
            if (Directory.Exists(Path.Combine(source, directory))) { Artifacts.TestCacheBundle.CopyDirectory(Path.Combine(source, directory), target); }
        }
        Directory.CreateDirectory(destination);
        File.Copy(Path.Combine(source, "projects.txt"), Path.Combine(destination, "projects.txt"), true);
    }
}
