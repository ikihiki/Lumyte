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

    [Parameter("Optional category required by RestoreTestCache.")]
    public string? ExpectedCacheCategory { get; set; }

    private Target ExportTestCacheCpu => definition => definition.Executes(() => ExportTestCacheAsync("Cpu"));
    private Target ExportTestCacheIntegration => definition => definition.Executes(() => ExportTestCacheAsync("Integration"));
    private Target ExportTestCacheGpu => definition => definition.Executes(() => ExportTestCacheAsync("Gpu"));
    private Target RestoreTestCache => definition => definition.Executes(() =>
    {
        if (TestCacheBundle is null) { throw new ArgumentException("RestoreTestCache requires --test-cache-bundle."); }
        TestCacheManifest manifest = Artifacts.TestCacheBundle.Restore(RepositoryDirectory,
            Path.GetFullPath(TestCacheBundle, RepositoryDirectory), ExpectedCacheCommit, ExpectedCacheCategory);
        MaterializeTestCacheMetadata(manifest.Category);
    });

    private async Task ExportTestCacheAsync(string category)
    {
        if (BuildPlanFile is not null) { throw new ArgumentException("Test cache export requires authoritative category discovery, not --build-plan-file."); }
        string relativeRoot = "artifacts/test-publish/" + category;
        string publishRoot = ArtifactPaths.Resolve(RepositoryDirectory, relativeRoot);
        if (Output is not null && Path.TrimEndingDirectorySeparator(Path.GetFullPath(Output, RepositoryDirectory)) != publishRoot)
        { throw new ArgumentException("Test transport output must use artifacts/test-publish/" + category); }
        string cacheRoot = Path.GetFullPath(ArtifactCache ?? "artifacts/build/cache", RepositoryDirectory);
        var cache = new BuildStageCache(RepositoryDirectory, cacheRoot);
        string categoryProject = "tests/Categories/Test" + category + ".proj";
        var query = new List<string> { "msbuild", categoryProject, "-nologo", "-target:CollectProjects", "-getItem:ProjectReference", "-p:Configuration=" + Configuration };
        if (GpuBackend is not null) { query.Add("-p:GpuBackend=" + GpuBackend); }
        if (Runtime is not null) { query.Add("-p:RuntimeIdentifier=" + Runtime); }
        if (Project is not null) { query.Add("-p:TestProjectPattern=" + ResolveTestCategoryProject(category)); }
        using var discovery = JsonDocument.Parse(await DotNetAsync(query.ToArray()).ConfigureAwait(false));
        var entries = new List<TestCacheEntry>();
        var assemblies = new List<string>();
        var names = new List<string>();
        foreach (JsonElement item in discovery.RootElement.GetProperty("Items").GetProperty("ProjectReference").EnumerateArray())
        {
            string project = item.GetProperty("FullPath").GetString()!;
            string publication = item.GetProperty("Publication").GetString()!;
            string output = relativeRoot + "/" + publication;
            string destination = ArtifactPaths.Resolve(RepositoryDirectory, output);
            (BuildPlan Plan, PlannedAction Root) prepared = await PrepareCachedProjectAsync(project, null, NoBuild, CancellationToken.None).ConfigureAwait(false);
            string target = await ResolvePreparedManagedTargetAsync(prepared.Plan, prepared.Root, CancellationToken.None).ConfigureAwait(false);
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
            foreach (PlannedAction action in prepared.Plan.Actions.Where(a => a.Kind == ActionKind.Build && a.Worker == "MSBuild" && a.Payload is not null))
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
            foreach (PlannedAction action in prepared.Plan.Actions.Where(a => a.Kind == ActionKind.Build && a.Worker == "MSBuild"))
            {
                (IReadOnlyList<string> Arguments, IReadOnlyDictionary<string, string> Environment) invocation =
                    await new Execution.MSBuildWorker(RepositoryDirectory, DotNetExecutable)
                        .PrepareInvocationAsync(prepared.Plan, action, CancellationToken.None).ConfigureAwait(false);
                string json = await Execution.ProcessRunner.RunAsync(DotNetExecutable,
                    new[] { "msbuild" }.Concat(invocation.Arguments).Concat(["-nologo", "-target:AssignTargetPaths",
                        "-getItem:ContentWithTargetPath,_NoneWithTargetPath"]), RepositoryDirectory, CancellationToken.None, invocation.Environment).ConfigureAwait(false);
                using var items = JsonDocument.Parse(json);
                foreach (JsonProperty group in items.RootElement.GetProperty("Items").EnumerateObject())
                {
                    foreach (JsonElement asset in group.Value.EnumerateArray())
                    {
                        if (!asset.TryGetProperty("CopyToPublishDirectory", out JsonElement copy)
                            || copy.GetString() is not ("Always" or "PreserveNewest" or "IfDifferent")) { continue; }
                        string assetPath = asset.GetProperty("FullPath").GetString()!;
                        string assetTarget = asset.GetProperty("TargetPath").GetString()!.Replace('\\', '/');
                        AddProjection(assetTarget, assetPath, action.Id + ":Content");
                    }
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
        string bundle = Path.GetFullPath(TestCacheBundle ?? "artifacts/test-cache/" + category, RepositoryDirectory);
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
