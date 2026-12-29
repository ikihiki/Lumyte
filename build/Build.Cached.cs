using System.Collections.Immutable;
using System.Text.Json;
using System.Xml.Linq;
using Lumyte.Build.Planning;

namespace Lumyte.Build;

internal sealed partial class Build
{
    private Task CompileCachedAsync()
    {
        string input = Project is null ? Path.GetFullPath(BuildSolution, RepositoryDirectory) : ResolveManagedProject(Project);
        ImmutableArray<string> roots = Path.GetExtension(input).Equals(".csproj", StringComparison.OrdinalIgnoreCase)
            ? [Path.GetRelativePath(RepositoryDirectory, input).Replace('\\', '/')]
            : XDocument.Load(input).Descendants("Project")
                .Select(element => (string?)element.Attribute("Path"))
                .Where(path => path is not null)
                .Select(path => Path.GetRelativePath(RepositoryDirectory,
                    Path.GetFullPath(path!, Path.GetDirectoryName(input)!)).Replace('\\', '/'))
                .Distinct(StringComparer.Ordinal).ToImmutableArray();
        return CompileCachedRootsAsync(roots);
    }

    private Task CompileCachedRootsAsync(ImmutableArray<string> roots) => WithPlanCancellationAsync(async token =>
    {
        if (roots.IsEmpty) { throw new InvalidDataException("The selected solution contains no project roots."); }
        var request = new PlanningRequest("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing)
        {
            BuildAll = true,
            Roots = roots,
            Configuration = Configuration,
            Runtime = Runtime,
            NoRestore = NoRestore,
            IsolateVariantOutputs = true,
            Properties = (HostOnly
                ? ImmutableDictionary<string, string>.Empty.Add("ShouldUnsetParentConfigurationAndPlatform", "false")
                : ImmutableDictionary<string, string>.Empty).SetItems(GpuBackend is null ? [] : new Dictionary<string, string> { ["GpuBackend"] = GpuBackend }),
        };
        var planner = new BuildPlanner(RepositoryDirectory, DotNetExecutable, new Hosting.GitBuildSource(RepositoryDirectory), new RepositoryBuildAdapters(RepositoryDirectory, DotNetExecutable));
        BuildPlan plan = await planner.CreateAsync(request, token).ConfigureAwait(false);
        await CreatePlanExecutor().ExecuteAsync(plan,
            plan.Actions.Where(action => action.Kind == ActionKind.Build).Select(action => action.Id).ToImmutableArray(), token).ConfigureAwait(false);
        if (plan.RequiresReplanning)
        {
            plan = await planner.CreateAsync(request, token).ConfigureAwait(false);
            if (plan.RequiresReplanning) { throw UnpreparedNativeInputs(plan, "Native preparation did not produce required managed inputs."); }
            await CreatePlanExecutor().ExecuteAsync(plan,
                plan.Actions.Where(action => action.Kind == ActionKind.Build).Select(action => action.Id).ToImmutableArray(), token).ConfigureAwait(false);
        }
    });
    private Task CachedProjectDistributionAsync(string project, string operation, IReadOnlyList<string> arguments,
        string output, IReadOnlyDictionary<string, string>? properties = null, bool invocationNoBuild = false) => WithPlanCancellationAsync(async token =>
    {
        (BuildPlan Plan, PlannedAction Root) prepared = await PrepareCachedProjectAsync(project, properties, invocationNoBuild, token).ConfigureAwait(false);
        BuildPlan plan = prepared.Plan;
        PlannedAction root = prepared.Root;
        string relativeProject = root.ProjectPath;
        (IReadOnlyList<string> Arguments, IReadOnlyDictionary<string, string> Environment) invocation = await new Execution.MSBuildWorker(RepositoryDirectory, DotNetExecutable)
            .PrepareInvocationAsync(plan, root, token).ConfigureAwait(false);
        string toolProperties = await Execution.ProcessRunner.RunAsync(DotNetExecutable, new[] { "msbuild" }.Concat(invocation.Arguments)
            .Concat(["-nologo", "-getProperty:" + string.Join(',', DistributionToolchain.PropertyNames)]), RepositoryDirectory, token, invocation.Environment).ConfigureAwait(false);
        using var toolEvaluation = JsonDocument.Parse(toolProperties);
        var selectedTools = toolEvaluation.RootElement.GetProperty("Properties").EnumerateObject()
            .ToDictionary(property => property.Name, property => property.Value.GetString() ?? "", StringComparer.OrdinalIgnoreCase);
        DistributionToolchain.Inputs distributionTools = await DistributionToolchain.CaptureAsync(RepositoryDirectory, DotNetExecutable, selectedTools,
            plan.ToolchainInputs.Where(input => input.ContentHash is not null).Select(input => input.Path), [], token).ConfigureAwait(false);
        string relativeOutput = Path.GetRelativePath(RepositoryDirectory, Path.GetFullPath(output, RepositoryDirectory)).Replace('\\', '/');
        ImmutableDictionary<string, string> identity = root.Properties.SetItem("Operation", operation)
            .SetItem("Arguments", JsonSerializer.Serialize(arguments.Where(argument => argument is not "--no-build" and not "--no-restore")))
            .SetItem("PrerequisiteIdentity", Fingerprint.Hash(string.Join("\n", plan.Actions.Where(action => action.Kind == ActionKind.Build)
                .OrderBy(action => action.Id, StringComparer.Ordinal).Select(action => action.Id + "=" + action.InputKey))));
        var stage = new Stages.CachedBuildStage(operation + ":" + relativeProject, new[] { typeof(Build).Assembly.Location }.Concat(distributionTools.Files).Distinct(StringComparer.Ordinal).ToArray(), [relativeOutput], identity)
        {
            ToolDirectories = plan.Actions.Where(action => action.Kind == ActionKind.Build && action.Worker == "MSBuild")
                .SelectMany(action => action.OutputDirectories.Take(1)).Distinct(StringComparer.Ordinal).ToArray(),
            SdkToolDirectories = distributionTools.Directories,
            EnvironmentNames = DistributionToolchain.ActiveEnvironmentNames,
        };
        var cache = new Stages.BuildStageCache(RepositoryDirectory,
            ArtifactCache is null ? null : Path.GetFullPath(ArtifactCache, RepositoryDirectory));
        await cache.ExecuteAsync(stage, async _ =>
        {
            await CreatePlanExecutor().ExecuteAsync(plan, [], token).ConfigureAwait(false);
            string outputDirectory = Path.GetFullPath(output, RepositoryDirectory);
            if (Directory.Exists(outputDirectory)) { Directory.Delete(outputDirectory, true); }
            Directory.CreateDirectory(outputDirectory);
            string workingOutput = Path.Combine(RepositoryDirectory, "artifacts/build/distribution-work", cache.GetKey(stage), "bin");
            if (Directory.Exists(workingOutput)) { Directory.Delete(workingOutput, true); }
            CopyPreparedDirectory(Path.GetFullPath(root.OutputDirectories[0], RepositoryDirectory), workingOutput);
            var command = new List<string> { arguments[0] };
            command.AddRange(invocation.Arguments);
            command.Add("-p:OutputPath=" + EscapeDistributionProperty(workingOutput + Path.DirectorySeparatorChar));
            command.AddRange(["-p:AppendTargetFrameworkToOutputPath=false", "-p:AppendRuntimeIdentifierToOutputPath=false"]);
            command.AddRange(arguments.Skip(2).Where(argument => argument is not "--no-build" and not "--no-restore"));
            // Managed compilation is already a separate cached action. SDK distribution
            // targets may perform their explicit browser packaging / AOT linking work.
            command.AddRange(["--no-build", "--no-restore"]);
            await Execution.ProcessRunner.RunAsync(DotNetExecutable, command, RepositoryDirectory, token, invocation.Environment).ConfigureAwait(false);
            if (arguments[0].Equals("publish", StringComparison.OrdinalIgnoreCase))
            {
                await Execution.NativeDeployment.PlacePublicationAsync(RepositoryDirectory, DotNetExecutable, plan, root, outputDirectory, token).ConfigureAwait(false);
            }
            await CreatePlanExecutor().ExecuteAsync(plan, [], token).ConfigureAwait(false);
            DistributionToolchain.Inputs currentTools = await DistributionToolchain.CaptureAsync(RepositoryDirectory, DotNetExecutable, selectedTools,
                plan.ToolchainInputs.Where(input => input.ContentHash is not null).Select(input => input.Path), [], token).ConfigureAwait(false);
            Stages.CachedBuildStage currentStage = stage with
            {
                InputFiles = new[] { typeof(Build).Assembly.Location }.Concat(currentTools.Files).Distinct(StringComparer.Ordinal).ToArray(),
                ToolDirectories = plan.Actions.Where(action => action.Kind == ActionKind.Build && action.Worker == "MSBuild")
                    .SelectMany(action => action.OutputDirectories.Take(1)).Distinct(StringComparer.Ordinal).ToArray(),
                SdkToolDirectories = currentTools.Directories,
                EnvironmentNames = DistributionToolchain.ActiveEnvironmentNames,
            };
            if (cache.GetKey(currentStage) != cache.GetKey(stage)) { throw new InvalidDataException("Distribution tool membership changed during execution; result was not cached."); }
        }, token).ConfigureAwait(false);

    });

    private static InvalidDataException UnpreparedNativeInputs(BuildPlan plan, string message) => new(message + "\n" +
        string.Join("\n", plan.Actions.Where(action => action.Reasons.Any(reason => reason.StartsWith("Required native preparation:", StringComparison.Ordinal)))
            .Select(action => action.ProjectPath + " [" + action.InputKey + "] " + string.Join("; ", action.Reasons)
                + " Outputs: " + string.Join(", ", action.OutputDirectories))));

    private static void CopyPreparedDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (string entry in Directory.EnumerateFileSystemEntries(source))
        {
            string target = Path.Combine(destination, Path.GetFileName(entry));
            if (Directory.Exists(entry))
            {
                if (new DirectoryInfo(entry).LinkTarget is not null) { throw new InvalidDataException("Prepared output directory cannot contain directory links."); }
                CopyPreparedDirectory(entry, target);
            }
            else
            {
                if (new FileInfo(entry).LinkTarget is not null) { throw new InvalidDataException("Prepared output directory cannot contain file links."); }
                File.Copy(entry, target, true);
                if (!OperatingSystem.IsWindows()) { File.SetUnixFileMode(target, File.GetUnixFileMode(entry)); }
            }
        }
    }

    private static string EscapeDistributionProperty(string value) => value.Replace("%", "%25", StringComparison.Ordinal)
        .Replace(";", "%3B", StringComparison.Ordinal).Replace(",", "%2C", StringComparison.Ordinal);

    private async Task<(BuildPlan Plan, PlannedAction Root)> PrepareCachedProjectAsync(string project,
        IReadOnlyDictionary<string, string>? properties, bool invocationNoBuild, CancellationToken token)
    {
        (BuildPlan Plan, IReadOnlyDictionary<string, PlannedAction> Roots) prepared = await PrepareCachedProjectsAsync([project], properties, invocationNoBuild, token).ConfigureAwait(false);
        string relative = Path.GetRelativePath(RepositoryDirectory, ResolveManagedProject(project)).Replace('\\', '/');
        return (prepared.Plan, prepared.Roots[relative]);
    }

    private Task<(BuildPlan Plan, IReadOnlyDictionary<string, PlannedAction> Roots)> PrepareCachedProjectsAsync(IReadOnlyCollection<string> projects,
        IReadOnlyDictionary<string, string>? properties, bool invocationNoBuild, CancellationToken token)
        => PrepareCachedProjectsCoreAsync(projects, properties, invocationNoBuild, false, token);

    private async Task<(BuildPlan Plan, IReadOnlyDictionary<string, PlannedAction> Roots)> PrepareCachedProjectsCoreAsync(IReadOnlyCollection<string> projects,
        IReadOnlyDictionary<string, string>? properties, bool invocationNoBuild, bool restoreMetadata, CancellationToken token, bool sdkWorkspace = false)
    {
        bool requirePrebuilt = NoBuild || invocationNoBuild;
        var roots = projects.Select(project => Path.GetRelativePath(RepositoryDirectory, ResolveManagedProject(project)).Replace('\\', '/'))
            .Distinct(StringComparer.Ordinal).ToImmutableArray();
        if (roots.IsEmpty) { throw new ArgumentException("Preparation requires at least one project."); }
        var request = new PlanningRequest("HEAD", "HEAD", true, requirePrebuilt ? MissingArtifactPolicy.RequirePrebuilt : MissingArtifactPolicy.BuildMissing)
        {
            BuildAll = true,
            Roots = roots,
            Configuration = Configuration,
            Runtime = Runtime,
            NoRestore = NoRestore || requirePrebuilt && !restoreMetadata,
            IsolateVariantOutputs = true,
            Properties = (properties is null ? ImmutableDictionary<string, string>.Empty : properties.ToImmutableDictionary())
                .SetItems(HostOnly ? new Dictionary<string, string> { ["ShouldUnsetParentConfigurationAndPlatform"] = "false" } : new Dictionary<string, string>())
                .SetItems(GpuBackend is null ? [] : new Dictionary<string, string> { ["GpuBackend"] = GpuBackend }),
        };
        var planner = new BuildPlanner(RepositoryDirectory, DotNetExecutable, new Hosting.GitBuildSource(RepositoryDirectory), new RepositoryBuildAdapters(RepositoryDirectory, DotNetExecutable, requirePreparedTools: requirePrebuilt));
        BuildPlan plan = await CreatePlanAsync().ConfigureAwait(false);
        await PrepareAsync().ConfigureAwait(false);
        if (plan.RequiresReplanning)
        {
            plan = await CreatePlanAsync().ConfigureAwait(false);
            if (plan.RequiresReplanning) { throw UnpreparedNativeInputs(plan, "Distribution prerequisites remain unprepared."); }
            await PrepareAsync().ConfigureAwait(false);
        }
        var managed = new Dictionary<string, PlannedAction>(StringComparer.Ordinal);
        foreach (string relativeProject in roots)
        {
            PlannedAction[] managedRoots = plan.Actions.Where(action => action.Kind == ActionKind.Build
            && action.Worker == "MSBuild" && action.ProjectPath == relativeProject
            && plan.SelectedRootActionIds.Contains(action.Id, StringComparer.Ordinal))
            .Where(action => request.Properties.All(property => action.Properties.TryGetValue(property.Key, out string? value)
                ? value == property.Value : property.Key switch
                {
                    "Configuration" => plan.Configuration == property.Value,
                    "RuntimeIdentifier" => plan.Runtime == property.Value,
                    _ => false,
                })).ToArray();
            if (managedRoots.Length != 1)
            {
                throw new InvalidDataException("Distribution requires one managed root variant matching the requested properties; select an explicit TargetFramework for multi-targeted roots: " + relativeProject);
            }
            managed.Add(relativeProject, managedRoots[0]);
        }
        return (plan, managed);

        async Task<BuildPlan> CreatePlanAsync()
        {
            while (true)
            {
                Console.WriteLine("Build preparation planning started.");
                var planningTimer = System.Diagnostics.Stopwatch.StartNew();
                BuildPlan candidate = await planner.CreateAsync(request, token).ConfigureAwait(false);
                ReportPreparationTiming($"Build preparation planning finished: {planningTimer.Elapsed.TotalSeconds:F1}s; actions={candidate.Actions.Length}; requires-native-replan={candidate.RequiresReplanning}.");
                if (!sdkWorkspace) { return candidate; }
                // A workspace loads every project with its own root globals. A reference
                // can also require other variants; keep those isolated, never select one
                // of them arbitrarily for the project's conventional SDK output.
                var expanded = roots.Concat(candidate.Actions
                    .Where(action => action.Kind == ActionKind.Build && action.Worker == "MSBuild")
                    .Select(action => action.ProjectPath)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToImmutableArray();
                if (expanded.Length == roots.Length) { return candidate; }
                roots = expanded;
                request = request with { Roots = roots };
            }
        }

        async Task PrepareAsync()
        {
            if (requirePrebuilt)
            {
                plan = plan with
                {
                    MissingArtifacts = MissingArtifactPolicy.RequirePrebuilt,
                    Actions = plan.Actions.Select(action => action.Kind == ActionKind.Build ? action with { Affected = false } : action).ToImmutableArray()
                };
            }
            Console.WriteLine($"Build preparation execution started: requires-native-replan={plan.RequiresReplanning}.");
            var executionTimer = System.Diagnostics.Stopwatch.StartNew();
            await CreatePlanExecutor().ExecuteAsync(plan,
                plan.Actions.Where(action => action.Kind == ActionKind.Build).Select(action => action.Id).ToImmutableArray(), token).ConfigureAwait(false);
            ReportPreparationTiming($"Build preparation execution finished: {executionTimer.Elapsed.TotalSeconds:F1}s; requires-native-replan={plan.RequiresReplanning}.");
        }
    }

    private static void ReportPreparationTiming(string message)
    {
        Console.WriteLine(message);
        if (string.Equals(Environment.GetEnvironmentVariable("GITHUB_ACTIONS"), "true", StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine("::notice title=Build preparation::" + message.Replace("%", "%25", StringComparison.Ordinal)
                .Replace("\r", "%0D", StringComparison.Ordinal).Replace("\n", "%0A", StringComparison.Ordinal));
        }
    }

    private string ResolveManagedProject(string project)
    {
        string path = Path.GetFullPath(project, RepositoryDirectory);
        if (!Directory.Exists(path)) { return path; }
        string[] projects = Directory.GetFiles(path, "*.csproj", SearchOption.TopDirectoryOnly);
        if (projects.Length != 1) { throw new ArgumentException("A project directory must contain exactly one csproj; select an explicit project file: " + project); }
        return projects[0];
    }

    private async Task<string> RunPreparedManagedProjectAsync(string project, IReadOnlyList<string> arguments,
        IReadOnlyDictionary<string, string?>? environment = null)
    {
        string output = "";
        await WithPlanCancellationAsync(async token =>
        {
            (BuildPlan Plan, PlannedAction Root) prepared = await PrepareCachedProjectAsync(project, null, invocationNoBuild: true, token).ConfigureAwait(false);
            string target = await ResolvePreparedManagedTargetAsync(prepared.Plan, prepared.Root, token).ConfigureAwait(false);
            output = await DotNetWithEnvironmentAsync(environment ?? new Dictionary<string, string?>(), [target, .. arguments]).ConfigureAwait(false);
        }).ConfigureAwait(false);
        return output;
    }

    private async Task<string> ResolvePreparedManagedTargetAsync(BuildPlan plan, PlannedAction root, CancellationToken token)
    {
        (IReadOnlyList<string> Arguments, IReadOnlyDictionary<string, string> Environment) invocation = await new Execution.MSBuildWorker(RepositoryDirectory, DotNetExecutable)
            .PrepareInvocationAsync(plan, root, token).ConfigureAwait(false);
        string target = (await Execution.ProcessRunner.RunAsync(DotNetExecutable, new[] { "msbuild" }.Concat(invocation.Arguments)
            .Concat(["-nologo", "-getProperty:TargetPath"]), RepositoryDirectory, token, invocation.Environment).ConfigureAwait(false)).Trim();
        target = Path.GetFullPath(target, RepositoryDirectory);
        if (!File.Exists(target) || !root.OutputDirectories.Any(directory => target.StartsWith(Path.GetFullPath(directory, RepositoryDirectory) + Path.DirectorySeparatorChar, StringComparison.Ordinal)))
        { throw new InvalidDataException("Prepared managed entry point is missing or outside its output inventory: " + root.ProjectPath); }
        return target;
    }
}
