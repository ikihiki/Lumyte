using System.Collections.Immutable;
using System.Reflection;
using System.Text.Json;
using System.Xml.Linq;
using Fallout.Common;
using Lumyte.Build.Artifacts;
using Lumyte.Build.Execution;
using Lumyte.Build.Planning;

namespace Lumyte.Build;

internal sealed partial class Build
{
    private readonly Dictionary<string, (HashSet<string> Categories, string? RuntimeOutput)> _sdkCacheScopes = new(StringComparer.Ordinal);

    private Target RestoreBuildCache => definition => definition.Executes(() => BuildCacheBundle is null
        ? PrepareSdkCacheAsync(true) : WithPlanCancellationAsync(RestoreTransferredBuildCacheAsync));

    private Target PrepareBuildCache => definition => definition.Executes(() => PrepareSdkCacheAsync(NoBuild));

    private Task PrepareSdkCacheAsync(bool requirePrebuilt) => WithPlanCancellationAsync(async token =>
    {
        string[] projects = await SelectSdkCacheProjectsAsync(token).ConfigureAwait(false);
        await RestoreCachedProjectsAsync(projects, token, requirePrebuilt).ConfigureAwait(false);
    });

    private async Task<string[]> SelectSdkCacheProjectsAsync(CancellationToken token)
    {
        _sdkCacheScopes.Clear();
        ImmutableArray<string> patterns = SelectedProjectPatterns();
        string[] categories = (Categories ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (patterns.IsEmpty && categories.Length == 0 && HostOnly)
        { patterns = [Path.GetRelativePath(RepositoryDirectory, BuildSolution).Replace('\\', '/')]; }
        if (patterns.IsEmpty && categories.Length == 0) { throw new ArgumentException("RestoreBuildCache requires --project, --projects-json or --categories."); }
        if (AffectedOnly) { throw new ArgumentException("RestoreBuildCache restores selected outputs; affected selection belongs to the build/test plan."); }
        string[] projects;
        if (categories.Length == 0 && patterns.All(pattern => pattern.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase)
            && File.Exists(Path.GetFullPath(pattern, RepositoryDirectory))))
        {
            projects = patterns.SelectMany(pattern =>
            {
                string solution = Path.GetFullPath(pattern, RepositoryDirectory);
                return XDocument.Load(solution).Descendants("Project").Select(element => (string?)element.Attribute("Path"))
                    .Where(path => path is not null).Select(path => Path.GetRelativePath(RepositoryDirectory,
                        Path.GetFullPath(path!, Path.GetDirectoryName(solution)!)).Replace('\\', '/'));
            }).Distinct(StringComparer.Ordinal).ToArray();
        }
        else if (categories.Length == 0 && patterns.All(pattern => pattern.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
            && File.Exists(Path.GetFullPath(pattern, RepositoryDirectory))))
        { projects = patterns.Distinct(StringComparer.Ordinal).ToArray(); }
        else if (categories.Length > 0 && Directory.Exists(Path.Combine(RepositoryDirectory, "tests/Categories")))
        {
            string[] definitions = Directory.GetFiles(Path.Combine(RepositoryDirectory, "tests/Categories"), "Test*.proj");
            var matches = new HashSet<string>(StringComparer.Ordinal);
            foreach (string pattern in categories)
            {
                string[] files = definitions.Where(path => System.IO.Enumeration.FileSystemName.MatchesSimpleExpression(pattern, Path.GetFileNameWithoutExtension(path).AsSpan()[4..], true)).ToArray();
                if (files.Length == 0) { throw new ArgumentException("Unknown cache restore category pattern: " + pattern); }
                matches.UnionWith(files);
            }
            foreach (string definition in matches.Order(StringComparer.Ordinal))
            {
                string category = Path.GetFileNameWithoutExtension(definition)[4..];
                var arguments = new List<string> { "msbuild", definition, "-nologo", "-target:CollectProjects", "-getItem:ProjectReference", MSBuildWorker.PropertyArgument("Configuration", Configuration) };
                if (GpuBackend is not null) { arguments.Add(MSBuildWorker.PropertyArgument("GpuBackend", GpuBackend)); }
                if (Runtime is not null) { arguments.Add(MSBuildWorker.PropertyArgument("RuntimeIdentifier", Runtime)); }
                using var data = JsonDocument.Parse(await Execution.ProcessRunner.RunAsync(DotNetExecutable, arguments, RepositoryDirectory, token).ConfigureAwait(false));
                foreach (JsonElement item in data.RootElement.GetProperty("Items").GetProperty("ProjectReference").EnumerateArray())
                {
                    string path = Path.GetRelativePath(RepositoryDirectory, item.GetProperty("FullPath").GetString()!).Replace('\\', '/');
                    bool test = item.TryGetProperty("TestAssembly", out JsonElement role) && role.GetString() == "true";
                    if (patterns.Length > 0 && (!test || RunSelection.Select([new RunCandidate(path, category)], [], patterns).IsEmpty)) { continue; }
                    string? output = null;
                    if (!test && item.TryGetProperty("Publication", out JsonElement publication))
                    {
                        string name = publication.GetString()!;
                        if (name.StartsWith("_support/", StringComparison.Ordinal)) { name = name[9..]; }
                        output = "artifacts/runtime-support/" + name;
                        _ = ArtifactPaths.Resolve(RepositoryDirectory, output);
                    }
                    if (_sdkCacheScopes.TryGetValue(path, out (HashSet<string> Categories, string? RuntimeOutput) scope))
                    {
                        if (scope.RuntimeOutput != output) { throw new InvalidDataException("Conflicting runtime output for " + path); }
                        scope.Categories.Add(category);
                    }
                    else { _sdkCacheScopes.Add(path, (new HashSet<string>(StringComparer.Ordinal) { category }, output)); }
                }
            }
            projects = _sdkCacheScopes.Keys.Order(StringComparer.Ordinal).ToArray();
        }
        else
        {
            var planner = new BuildPlanner(RepositoryDirectory, DotNetExecutable, new Hosting.GitBuildSource(RepositoryDirectory), new RepositoryBuildAdapters(RepositoryDirectory, DotNetExecutable, true));
            IReadOnlyList<BoundaryProject> graph = await planner.ReadBoundaryGraphAsync(token,
                new PlanningRequest(Head, Head, false, MissingArtifactPolicy.RequirePrebuilt)
                { Configuration = Configuration, Runtime = Runtime, Properties = RunProperties, NoRestore = NoRestore }).ConfigureAwait(false);
            RunCandidate[] candidates = graph.Where(project => categories.Length == 0 || project.IsTest)
                .Select(project => new RunCandidate(project.Project, project.Category)).Distinct().ToArray();
            if (categories.Any(pattern => !RunSelection.Select(candidates, [pattern], []).Any()))
            { throw new ArgumentException("Unknown cache restore category pattern."); }
            projects = RunSelection.Select(candidates, categories, patterns).Select(project => project.ProjectPath).Distinct(StringComparer.Ordinal).ToArray();
        }
        if (projects.Length == 0) { throw new ArgumentException("No projects match the cache restore selection."); }
        return projects;
    }

    private async Task RestoreCachedProjectsAsync(IReadOnlyCollection<string> projects, CancellationToken token, bool requirePrebuilt = true)
    {
        (BuildPlan Plan, IReadOnlyDictionary<string, PlannedAction> Roots) prepared = await PrepareCachedProjectsCoreAsync(
            projects, RunProperties, requirePrebuilt, !NoRestore, token).ConfigureAwait(false);
        IEnumerable<PlannedAction> sdkProjects = prepared.Roots.Values;
        if (HostOnly)
        {
            // A design-time workspace loads project references outside its solution too.
            // Keep explicitly selected variants, but do not omit indirect SDK metadata.
            var explicitProjects = prepared.Roots.Keys.ToHashSet(StringComparer.Ordinal);
            sdkProjects = sdkProjects.Concat(prepared.Plan.Actions.Where(action => action.Kind == ActionKind.Build
                && action.Worker == "MSBuild" && !explicitProjects.Contains(action.ProjectPath)));
        }
        await MaterializeSdkProjectsAsync(prepared.Plan, sdkProjects, token,
            prepared.Roots.Values.Where(action => _sdkCacheScopes.TryGetValue(action.ProjectPath, out (HashSet<string> Categories, string? RuntimeOutput) scope) && scope.RuntimeOutput is not null)
                .ToDictionary(action => action.Id, action => _sdkCacheScopes[action.ProjectPath].RuntimeOutput!, StringComparer.Ordinal)).ConfigureAwait(false);
        await CreatePlanExecutor().ExecuteAsync(prepared.Plan, [], token).ConfigureAwait(false);
    }

    private async Task MaterializeSdkProjectsAsync(BuildPlan plan, IEnumerable<PlannedAction> roots, CancellationToken token, IReadOnlyDictionary<string, string>? runtimeOutputs = null, bool cachedNativeResults = false)
    {
        string cache = Path.GetFullPath(ArtifactCache ?? "artifacts/build/cache", RepositoryDirectory);
        var store = new ArtifactStore(RepositoryDirectory, cache);
        var destinations = new HashSet<string>(StringComparer.Ordinal);
        foreach (PlannedAction action in roots.OrderBy(action => action.ProjectPath, StringComparer.Ordinal))
        {
            if (action.OutputDirectories.Length != 2) { throw new InvalidDataException("A managed artifact requires bin and intermediate outputs."); }
            string[] isolated = ["BaseOutputPath", "OutputPath", "BaseIntermediateOutputPath", "IntermediateOutputPath", "AppendTargetFrameworkToOutputPath", "AppendRuntimeIdentifierToOutputPath", "DefaultItemExcludesInProjectFolder"];
            var properties = action.Properties.Where(pair => !isolated.Contains(pair.Key, StringComparer.OrdinalIgnoreCase)).ToDictionary(pair => pair.Key, pair => pair.Value);
            properties["Configuration"] = action.Properties.GetValueOrDefault("Configuration", plan.Configuration);
            properties["NoBuild"] = "true";
            properties["LumyteNativeSkip"] = "true";
            properties["LumyteCacheMetadataRestore"] = "true";
            string project = Path.GetFullPath(action.ProjectPath, RepositoryDirectory);
            string[] arguments = properties.Select(pair => MSBuildWorker.PropertyArgument(pair.Key, pair.Value)).ToArray();
            string json = await Execution.ProcessRunner.RunAsync(DotNetExecutable,
                new[] { "msbuild", project, "-nologo", "-getProperty:TargetDir,IntermediateOutputPath,MSBuildProjectExtensionsPath" }.Concat(arguments), RepositoryDirectory, token).ConfigureAwait(false);
            using var evaluation = JsonDocument.Parse(json);
            JsonElement values = evaluation.RootElement.GetProperty("Properties");
            string Resolve(string name) => Path.GetFullPath(values.GetProperty(name).GetString()!, Path.GetDirectoryName(project)!);
            string[] output = [Path.TrimEndingDirectorySeparator(Resolve("TargetDir")), Path.TrimEndingDirectorySeparator(Resolve("IntermediateOutputPath"))];
            var projection = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int index = 0; index < output.Length; index++)
            {
                string directory = Path.GetRelativePath(RepositoryDirectory, output[index]).Replace('\\', '/').TrimEnd('/');
                _ = ArtifactPaths.Resolve(RepositoryDirectory, directory);
                if (!destinations.Add(directory)) { throw new InvalidDataException("Multiple variants map to the same SDK output; select a distinct configuration/framework: " + directory); }
                if (plan.Inputs.Any(input => input.ContentHash is not null && (input.Path == directory || input.Path.StartsWith(directory + "/", StringComparison.Ordinal))))
                { throw new InvalidDataException("SDK output overlaps a source input: " + directory); }
                foreach (Assembly? assembly in new[] { Assembly.GetEntryAssembly(), typeof(PlanExecutor).Assembly })
                {
                    if (assembly is not null && assembly.Location.StartsWith(output[index] + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                    { throw new InvalidDataException("Cannot restore over the running build coordinator."); }
                }
                projection[action.OutputDirectories[index]] = directory;
            }
            if (!NoRestore)
            {
                await Execution.ProcessRunner.RunAsync(DotNetExecutable, new[] { "restore", project, "--no-dependencies" }.Concat(arguments), RepositoryDirectory, token).ConfigureAwait(false);
            }
            else if (!File.Exists(Path.Combine(Resolve("MSBuildProjectExtensionsPath"), "project.assets.json")))
            { throw new InvalidDataException("NoRestore requires existing SDK assets for " + action.ProjectPath); }
            if (!store.TryRestore(action.InputKey, action.OutputDirectories, out _, projection))
            { throw new InvalidDataException("Required build artifact is missing: " + action.ProjectPath); }
            if (cachedNativeResults) { await NativeDeployment.PlaceCachedPublicationAsync(RepositoryDirectory, plan, action, output[0], token).ConfigureAwait(false); }
            else { await NativeDeployment.PlacePublicationAsync(RepositoryDirectory, DotNetExecutable, plan, action, output[0], token).ConfigureAwait(false); }
            if (runtimeOutputs is not null && runtimeOutputs.TryGetValue(action.Id, out string? runtimeOutput))
            {
                if (!runtimeOutput.StartsWith("artifacts/runtime-support/", StringComparison.Ordinal)) { throw new InvalidDataException("Runtime projection must stay in its execution directory."); }
                string runtimeDirectory = ArtifactPaths.Resolve(RepositoryDirectory, runtimeOutput);
                if (!store.TryRestore(action.InputKey, action.OutputDirectories, out _, new Dictionary<string, string> { [action.OutputDirectories[0]] = runtimeOutput }))
                { throw new InvalidDataException("Missing runtime projection for " + action.ProjectPath); }
                if (cachedNativeResults) { await NativeDeployment.PlaceCachedPublicationAsync(RepositoryDirectory, plan, action, runtimeDirectory, token).ConfigureAwait(false); }
                else { await NativeDeployment.PlacePublicationAsync(RepositoryDirectory, DotNetExecutable, plan, action, runtimeDirectory, token).ConfigureAwait(false); }
            }
            Console.WriteLine("Restored SDK project outputs: " + action.ProjectPath);
        }
    }
}
