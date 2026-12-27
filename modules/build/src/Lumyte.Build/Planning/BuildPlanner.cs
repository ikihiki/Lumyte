using System.Collections.Immutable;
using System.Diagnostics;
using System.Text.Json;
using Lumyte.Build.Modules;
using Lumyte.Build.Native;

namespace Lumyte.Build.Planning;

/// <summary>Evaluates modules and project variants to select affected work and required dependencies.</summary>
/// <param name="root">The repository root used to resolve and validate paths.</param>
/// <param name="dotnetPath">The selected dotnet executable for the pinned SDK.</param>
/// <param name="source">The repository source required when creating a plan.</param>
/// <param name="adapter">Optional repository-owned producer declaration adapter.</param>
public sealed class BuildPlanner(string root, string dotnetPath, IRepositorySource? source = null, IProjectBuildAdapter? adapter = null) : IBuildPlanner
{
    private readonly string _root = Path.GetFullPath(root);
    /// <summary>Performs check boundaries asynchronously, observing cancellation.</summary>
    /// <param name="token">The cancellation request for this operation.</param>
    public async Task CheckBoundariesAsync(CancellationToken token = default) => _ = await ReadBoundaryGraphAsync(token);
    /// <summary>Evaluates all owned project variants and checks module boundaries without building products or reading Git.</summary>
    /// <param name="token">The cancellation request for this operation.</param>
    /// <param name="evaluationRequest">Optional configuration, runtime, properties and restoration policy for discovery.</param>
    /// <returns>The evaluated project variants, including test categories and resolved dependency identities.</returns>
    public async Task<IReadOnlyList<BoundaryProject>> ReadBoundaryGraphAsync(CancellationToken token = default, PlanningRequest? evaluationRequest = null)
    {
        var catalog = ModuleCatalog.Load(_root);
        var diagnostics = new List<string>();
        Dictionary<string, Node> graph = await EvaluateAsync(_root, catalog, evaluationRequest ?? new("HEAD", "HEAD", false, MissingArtifactPolicy.BuildMissing), token, true, diagnostics);
        diagnostics.AddRange(BoundaryValidator.GetViolations(catalog, References(graph)));
        if (diagnostics.Count > 0)
        {
            throw new InvalidDataException("Boundary check failed:\n" + string.Join("\n", diagnostics.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)));
        }
        return graph.Values.OrderBy(n => n.Id, StringComparer.Ordinal)
            .Select(n => new BoundaryProject(n.Id, n.Project, n.IsTest, n.Category, n.Dependencies.ToImmutableArray())).ToArray();
    }
    /// <summary>Performs create asynchronously, observing cancellation.</summary>
    /// <param name="request">The request used by this operation.</param>
    /// <param name="cancellationToken">The cancellation request for this operation.</param>
    public async Task<BuildPlan> CreateAsync(PlanningRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.BaseRef) || string.IsNullOrWhiteSpace(request.Configuration))
        {
            throw new ArgumentException("Base and configuration are required");
        }

        // Require a source before invoking tools or creating evaluation outputs.
        if (source is null)
        {
            throw new InvalidOperationException("A repository source is required to create a plan");
        }
        await using RepositorySnapshot snapshot = await source.PrepareAsync(request, cancellationToken);
        if (string.IsNullOrWhiteSpace(snapshot.BaseCommit) || string.IsNullOrWhiteSpace(snapshot.HeadCommit)
            || !Path.IsPathFullyQualified(snapshot.BaseDirectory) || !Directory.Exists(snapshot.BaseDirectory)
            || !Path.IsPathFullyQualified(snapshot.HeadDirectory) || !Directory.Exists(snapshot.HeadDirectory)
            || snapshot.ChangedPaths.IsDefault || snapshot.Inventory.IsDefault)
        {
            throw new InvalidDataException("Invalid repository source snapshot");
        }
        foreach (string path in snapshot.ChangedPaths.Concat(snapshot.Inventory))
        {
            ValidateSourcePath(path);
        }
        string head = snapshot.HeadCommit, @base = snapshot.BaseCommit;
        string toolchain = (await RunAsync(dotnetPath, _root, cancellationToken, "--version")).Trim();
        string evaluationRoot = snapshot.HeadDirectory;
        string baseSnapshot = snapshot.BaseDirectory;
        var catalog = ModuleCatalog.Load(evaluationRoot);
        Dictionary<string, Node> graph = await EvaluateAsync(evaluationRoot, catalog, request, cancellationToken); Validate(catalog, graph);
        Dictionary<string, Node> oldGraph;
        // Initial adoption may introduce module definitions. In that case all head nodes are affected.
        bool oldDefinitions = ModuleCatalog.Files(baseSnapshot, "*.slnx").Any(p => File.ReadAllText(p).Contains("Lumyte.Module", StringComparison.Ordinal));
        if (oldDefinitions && !request.BuildAll) { var oldCatalog = ModuleCatalog.Load(baseSnapshot); oldGraph = await EvaluateAsync(baseSnapshot, oldCatalog, request, cancellationToken, inspectPreparedOutputs: false, purpose: EvaluationPurpose.Historical); Validate(oldCatalog, oldGraph); }
        else
        {
            oldGraph = [];
        }

        string sdkListing = await RunAsync(dotnetPath, _root, cancellationToken, "--list-sdks");
        string? sdkEntry = sdkListing.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault(line => line.StartsWith(toolchain + " [", StringComparison.Ordinal) && line.EndsWith(']'));
        if (sdkEntry is null) { throw new InvalidDataException("The active SDK directory could not be resolved for toolchain fingerprinting."); }
        string sdkRoot = Path.Combine(sdkEntry[(toolchain.Length + 2)..^1], toolchain);
        string[] sdkTools = ["MSBuild.dll", "Microsoft.Build.dll", "Microsoft.Build.Tasks.Core.dll", "NuGet.Build.Tasks.dll",
            "MSBuild.deps.json", "MSBuild.runtimeconfig.json", "Microsoft.Build.Framework.dll", "Microsoft.Build.Utilities.Core.dll",
            "Roslyn/bincore/csc.dll", "Roslyn/bincore/csc.deps.json", "Roslyn/bincore/csc.runtimeconfig.json",
            "Roslyn/bincore/Microsoft.CodeAnalysis.dll", "Roslyn/bincore/Microsoft.CodeAnalysis.CSharp.dll",
            OperatingSystem.IsWindows() ? "../../dotnet.exe" : "../../dotnet"];
        IEnumerable<string> externalInputs = graph.Values.SelectMany(node => node.Inputs)
            .Where(path => Path.IsPathRooted(path) || path.StartsWith("../", StringComparison.Ordinal)).Select(path => Path.GetFullPath(path, evaluationRoot));
        var toolchainInputs = Fingerprint.Capture(_root, sdkTools.Select(path => Path.Combine(sdkRoot, path)).Concat(externalInputs))
            .Select(input => input with { Path = Path.GetFullPath(input.Path, _root).Replace('\\', '/') }).ToImmutableArray();
        string sdkBinaryFingerprint = Fingerprint.Compute(toolchainInputs.Where(input => sdkTools.Any(tool => input.Path == Path.GetFullPath(Path.Combine(sdkRoot, tool)).Replace('\\', '/'))));

        var changed = snapshot.ChangedPaths.ToHashSet(StringComparer.Ordinal);
        var affected = new HashSet<string>(StringComparer.Ordinal); var recognized = new HashSet<string>(StringComparer.Ordinal);
        foreach (Node? node in graph.Values.Concat(oldGraph.Values))
        {
            foreach (string path in node.Inputs)
            {
                if (changed.Contains(path)) { affected.Add(node.Id); recognized.Add(path); }
            }
        }

        var nativeAffected = new HashSet<string>(StringComparer.Ordinal);
        foreach (Node? node in graph.Values.Concat(oldGraph.Values))
        {
            foreach (NativeBuildDefinition native in node.Native)
            {
                foreach (string file in NativeBuildWorker.CollectInputFiles(native))
                { string relative = Path.GetRelativePath(native.RepositoryRoot, file).Replace('\\', '/'); if (changed.Contains(relative)) { nativeAffected.Add(node.Id); recognized.Add(relative); } }
            }
        }

        string[] unknownPaths = changed.Except(recognized).Where(path => !ModuleCatalog.Excluded(path) && !IsDocumentation(path)).Order(StringComparer.Ordinal).ToArray();
        bool unknown = unknownPaths.Length > 0;
        string unknownFingerprint = unknown ? Fingerprint.Compute(Fingerprint.Capture(evaluationRoot, unknownPaths)) : "";
        if (unknown || !oldDefinitions)
        {
            affected.UnionWith(graph.Keys);
        }

        bool added;
        do { added = false; foreach (Node? node in graph.Values.Concat(oldGraph.Values)) { if (node.Dependencies.Any(affected.Contains)) { added |= affected.Add(node.Id); } } } while (added);
        var compileAffected = affected.ToHashSet(StringComparer.Ordinal);
        compileAffected.UnionWith(nativeAffected.Where(id => (graph.TryGetValue(id, out Node? currentNode) && currentNode.NativeCompilationKeys.Count > 0)
            || (oldGraph.TryGetValue(id, out Node? previousNode) && previousNode.NativeCompilationKeys.Count > 0)));
        do { added = false; foreach (Node node in graph.Values.Concat(oldGraph.Values)) { if (node.Dependencies.Any(compileAffected.Contains)) { added |= compileAffected.Add(node.Id); } } } while (added);
        affected.UnionWith(nativeAffected);
        do { added = false; foreach (Node? node in graph.Values.Concat(oldGraph.Values)) { if (node.Dependencies.Any(affected.Contains)) { added |= affected.Add(node.Id); } } } while (added);
        foreach (string requestedRoot in request.Roots)
        {
            ValidateSourcePath(requestedRoot);
            if (!graph.Values.Any(node => node.Project == requestedRoot))
            {
                throw new ArgumentException("Unknown planning root: " + requestedRoot);
            }
        }
        bool IsRequestedRoot(Node node) => (!request.BuildAll || request.Roots.IsDefaultOrEmpty || node.IsEntryRoute)
            && (request.Roots.IsDefaultOrEmpty || request.Roots.Contains(node.Project, StringComparer.Ordinal))
            && (request.RequestedCategory is null || node.IsTest && string.Equals(node.Category, request.RequestedCategory, StringComparison.OrdinalIgnoreCase));
        var selected = graph.Values.Where(node => IsRequestedRoot(node) && (request.BuildAll || affected.Contains(node.Id)))
            .Select(node => node.Id).ToHashSet(StringComparer.Ordinal);
        var selectedRoots = selected.ToHashSet(StringComparer.Ordinal);
        void Select(string id) { foreach (string dep in graph[id].Dependencies) { if (selected.Add(dep)) { Select(dep); } } }
        foreach (string? id in selected.ToArray())
        {
            Select(id);
        }

        string[] unsupported = selected.SelectMany(id => graph[id].UnsupportedReasons.Select(reason => graph[id].Project + ": " + reason)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        if (unsupported.Length > 0)
        {
            throw new NotSupportedException("Selected projects require unsupported legacy toolchain adapters:\n" + string.Join("\n", unsupported));
        }
        ImmutableArray<PlannedAction>.Builder actions = ImmutableArray.CreateBuilder<PlannedAction>(); var keys = new Dictionary<string, string>(StringComparer.Ordinal); var visiting = new HashSet<string>();
        Node ResolveNativeTool(Node owner, string project)
        {
            Node[] candidates = owner.Dependencies.Select(id => graph[id]).Where(node => node.Project == project).ToArray();
            if (candidates.Length != 1)
            { throw new InvalidDataException("Ambiguous or missing evaluated native tool reference: " + project + " for owner " + owner.Id); }
            return candidates[0];
        }
        NativeBuildDefinition BindNative(Node owner, NativeBuildDefinition native)
        {
            if (!native.Options.TryGetValue("PrerequisiteProjects", out string? json)) { return native; }
            string[] projects = JsonSerializer.Deserialize<string[]>(json) ?? [];
            var prerequisiteKeys = new SortedDictionary<string, string>(StringComparer.Ordinal);
            var prerequisiteActions = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (string project in projects)
            {
                Node tool = ResolveNativeTool(owner, project);
                prerequisiteKeys.Add(project, Key(tool.Id));
                prerequisiteActions.Add(project, "build:" + tool.Id);
            }
            var options = new Dictionary<string, string>(native.Options)
            {
                ["PrerequisiteKeys"] = JsonSerializer.Serialize(prerequisiteKeys),
                ["PrerequisiteActionIds"] = JsonSerializer.Serialize(prerequisiteActions),
            };
            return native with { Options = options };
        }
        string Key(string id)
        {
            if (keys.TryGetValue(id, out string? key))
            {
                return key;
            }

            if (!visiting.Add(id))
            {
                throw new InvalidDataException($"Dependency cycle: {id}");
            }

            Node node = graph[id];
            // External imports must not encode the provider's temporary snapshot directory depth.
            var inputs = Fingerprint.Capture(evaluationRoot, node.Inputs)
                .Select(file => file.Path == ".." || file.Path.StartsWith("../", StringComparison.Ordinal) || Path.IsPathRooted(file.Path)
                    ? file with { Path = Path.GetFullPath(file.Path, evaluationRoot).Replace('\\', '/') } : file)
                .ToImmutableArray();
            key = Fingerprint.Hash("planner-v1\n" + Fingerprint.Capture(_root, [typeof(BuildPlanner).Assembly.Location])[0].ContentHash + "\n" + toolchain + "\n" + sdkBinaryFingerprint + "\n" + node.Id + "\n" + System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier + "\n" + node.CompilerIdentity + "\n" + Fingerprint.Compute(inputs) + "\n" + string.Join("\n", node.Dependencies.Order(StringComparer.Ordinal).Select(Key)) + "\n" + string.Join("\n", node.Native.Where(n => n.Outputs.Any(o => o.Usage.Any(u => u is "Compile" or "Link" or "Resource"))).Select(n => NativeBuildWorker.GetInputKey(BindNative(node, n))).Order(StringComparer.Ordinal)) + "\n" + unknownFingerprint);
            visiting.Remove(id); return keys[id] = key;
        }
        var checkedNodes = new HashSet<string>(StringComparer.Ordinal);
        var checkingNodes = new HashSet<string>(StringComparer.Ordinal);
        void CheckCycle(string id)
        {
            if (checkedNodes.Contains(id)) { return; }
            if (!checkingNodes.Add(id)) { throw new InvalidDataException("Dependency cycle: " + id); }
            foreach (string dependency in graph[id].Dependencies) { CheckCycle(dependency); }
            checkingNodes.Remove(id);
            checkedNodes.Add(id);
        }
        foreach (string nodeId in graph.Keys) { CheckCycle(nodeId); }
        foreach (string nodeId in selected) { Key(nodeId); }
        // Tool prerequisites participate in producer identity. Readiness must use the
        // same bound definition as execution, never the earlier declaration-only key.
        foreach (string nodeId in selected)
        {
            Node node = graph[nodeId];
            node.PreparationKeys.Clear();
            node.PreparationFailures.Clear();
            foreach (NativeBuildDefinition declaration in node.Native.Where(native => native.Outputs.Any(output => output.Usage.Any(usage => usage is "Compile" or "Link"))))
            {
                NativeBuildDefinition bound = BindNative(node, declaration);
                string key = NativeBuildWorker.GetInputKey(bound);
                NativeBuildDefinition prepared = NativeBuildWorker.Rebase(bound, _root);
                try
                {
                    if (NativeBuildWorker.GetInputKey(prepared) != key) { node.PreparationKeys.Add(key); node.PreparationFailures[key] = "Producer identity differs between evaluation and execution roots."; continue; }
                    NativeBuildWorker.ReadResult(prepared);
                }
                catch (IOException error) when (error is FileNotFoundException or DirectoryNotFoundException)
                { node.PreparationKeys.Add(key); node.PreparationFailures[key] = error.Message; }
                catch (InvalidOperationException error) when (error.Message.StartsWith("Staged native inventory file is missing:", StringComparison.Ordinal))
                { node.PreparationKeys.Add(key); node.PreparationFailures[key] = error.Message; }
            }
        }
        bool requiresReplanning = selected.Any(id => graph[id].NeedsPreparation);
        var preparationKeys = selected.SelectMany(id => graph[id].PreparationKeys).ToHashSet(StringComparer.Ordinal);


        var nativeIds = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (NativeBuildDefinition native in selected.Order(StringComparer.Ordinal)
            .SelectMany(id => graph[id].Native.Select(definition => BindNative(graph[id], definition))))
        {
            string key = NativeBuildWorker.GetInputKey(native); if (nativeIds.ContainsKey(key))
            {
                continue;
            }

            string actionId = "native:" + key; nativeIds.Add(key, actionId);
            string[] toolActions = native.Options.TryGetValue("PrerequisiteActionIds", out string? prerequisiteActionsJson)
                ? (JsonSerializer.Deserialize<SortedDictionary<string, string>>(prerequisiteActionsJson) ?? throw new InvalidDataException("Invalid native prerequisite bindings.")).Values.ToArray() : [];
            if (toolActions.Any(action => !selected.Contains(action["build:".Length..])))
            { throw new InvalidDataException("Native tool must be an evaluated project-reference prerequisite."); }
            string payload = JsonSerializer.Serialize(NativeBuildWorker.Rebase(native, _root));
            actions.Add(new(actionId, ActionKind.Build, Path.GetRelativePath(evaluationRoot, native.ProjectPath).Replace('\\', '/'), native.Configuration + "|" + native.RuntimeIdentifier, key, toolActions.ToImmutableArray(), [preparationKeys.Contains(key) ? "Required native preparation: " + string.Join("; ", selected.SelectMany(id => graph[id].PreparationFailures).Where(failure => failure.Key == key).Select(failure => failure.Value).Distinct(StringComparer.Ordinal)) : "Required native producer"]) { Worker = native.Kind, Payload = payload, Affected = preparationKeys.Contains(key) || unknown || !oldDefinitions || NativeBuildWorker.CollectInputFiles(native).Any(f => changed.Contains(Path.GetRelativePath(evaluationRoot, f).Replace('\\', '/'))), OutputDirectories = [Path.GetRelativePath(evaluationRoot, NativeBuildWorker.GetOutputDirectory(native)).Replace('\\', '/').TrimEnd('/')] });
        }
        var preparationTools = new HashSet<string>(StringComparer.Ordinal);
        void IncludePreparationTool(string id)
        {
            if (!preparationTools.Add(id)) { return; }
            if (graph[id].NeedsPreparation)
            { throw new InvalidDataException("Native preparation tool requires unprepared generated inputs: " + graph[id].Project); }
            foreach (string dependency in graph[id].Dependencies) { IncludePreparationTool(dependency); }
        }
        if (requiresReplanning)
        {
            foreach (string toolAction in actions.SelectMany(action => action.PrerequisiteIds).Distinct(StringComparer.Ordinal))
            { IncludePreparationTool(toolAction["build:".Length..]); }
        }
        IEnumerable<string> managedSelection = requiresReplanning ? preparationTools : selected;
        foreach (string id in managedSelection.Order(StringComparer.Ordinal))
        {
            Node node = graph[id]; string buildId = "build:" + id;
            ImmutableDictionary<string, string> props = node.WorkerProperties.SetItem("TargetFramework", node.Tfm);
            if (props.GetValueOrDefault("Configuration") == request.Configuration)
            {
                props = props.Remove("Configuration");
            }

            if (props.GetValueOrDefault("RuntimeIdentifier") == request.Runtime || (request.Runtime is null && props.GetValueOrDefault("RuntimeIdentifier") == ""))
            {
                props = props.Remove("RuntimeIdentifier");
            }

            string? consumerPayload = node.Native.Count == 0 ? null : JsonSerializer.Serialize(node.Native.Select(n => NativeBuildWorker.Rebase(BindNative(node, n), _root)).ToArray());
            actions.Add(new(buildId, ActionKind.Build, node.Project, node.Variant, Key(id), node.Dependencies.Order(StringComparer.Ordinal).Select(d => "build:" + d).Concat(node.Native.Select(n => nativeIds[NativeBuildWorker.GetInputKey(BindNative(node, n))])).Distinct().ToImmutableArray(), [affected.Contains(id) ? "Changed input or downstream consumer" : "Required upstream dependency"])
            { Affected = compileAffected.Contains(id), Properties = props, OutputDirectories = node.Outputs, Payload = consumerPayload, HasEvaluatedDeploymentEdges = true, DeploymentPrerequisiteIds = node.DeploymentDependencies.Order(StringComparer.Ordinal).Select(dependency => "build:" + dependency).ToImmutableArray() });
            bool verifySelected = node.IsTest && (affected.Contains(id) || request.VerifyAllRequestedTests && selectedRoots.Contains(id));
            if (!requiresReplanning && request.PublishProfile is not null && selectedRoots.Contains(id))
            {
                string publishId = "publish:" + id;
                actions.Add(new(publishId, ActionKind.Publish, node.Project, node.Variant, Fingerprint.Hash(Key(id) + "\npublish\n" + request.PublishProfile + "\n" + PropertyKey(request.PublishProperties)), [buildId], ["Prepare explicit distribution without compilation"]) { Payload = consumerPayload, Category = node.Category, HasEvaluatedDeploymentEdges = true, DeploymentPrerequisiteIds = [buildId], Properties = props.SetItems(request.PublishProperties).SetItem("NoBuild", "true").SetItem("NoRestore", "true"), OutputDirectories = node.Outputs.Select(p => p + "/publish").Take(1).ToImmutableArray() });
            }
            if (!requiresReplanning && verifySelected)
            {
                actions.Add(new("verify:" + id, ActionKind.Verify, node.Project, node.Variant, Fingerprint.Hash(Key(id) + "\nverify"), [buildId], ["Affected test must execute from build outputs"]) { Payload = consumerPayload, Category = node.Category, Properties = props });
            }
        }
        // Capture every tracked and untracked non-generated file, not only known graph inputs:
        // unknown/new inputs must invalidate execution as well as evaluated project inputs.
        IEnumerable<string> paths = snapshot.Inventory.Where(p => !ModuleCatalog.Excluded(p)).Concat(graph.Values.SelectMany(n => n.Inputs));
        ImmutableArray<InputFile> captured = Fingerprint.Capture(evaluationRoot, paths.Where(p => !p.StartsWith("../", StringComparison.Ordinal) && !Path.IsPathRooted(p)));
        return new(1, @base, head, Fingerprint.Compute(captured), actions.ToImmutable()) { RepositoryRoot = _root, Configuration = request.Configuration, Runtime = request.Runtime, NoRestore = request.NoRestore, MissingArtifacts = request.MissingArtifacts, Inputs = captured, ToolchainFingerprint = toolchain, ToolchainInputs = toolchainInputs, RequiresReplanning = requiresReplanning, SelectedRootActionIds = selectedRoots.Select(id => "build:" + id).Order(StringComparer.Ordinal).ToImmutableArray(), SelectedRootProjects = selectedRoots.Select(id => graph[id].Project).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToImmutableArray(), RequiresSourceValidation = true };
    }
    private static bool IsManagedAssembly(string path)
    {
        if (!path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) { return false; }
        try
        {
            using FileStream stream = File.OpenRead(path);
            using var image = new System.Reflection.PortableExecutable.PEReader(stream);
            return image.HasMetadata && image.PEHeaders.CorHeader is { } header
                && (header.Flags & System.Reflection.PortableExecutable.CorFlags.ILOnly) != 0;
        }
        catch (BadImageFormatException) { return false; }
    }

    // Provider data must not escape the evaluation root or smuggle metadata into inputs.
    internal static void ValidateSourcePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path) || path.Contains('\\')
            || path.Split('/').Any(part => part is "" or "." or ".." or ".git"))
        {
            throw new InvalidDataException("Invalid repository-relative source path: " + path);
        }
    }
    private static bool IsDocumentation(string path) => path.EndsWith(".md", StringComparison.OrdinalIgnoreCase) || path.StartsWith("docs/", StringComparison.Ordinal);
    private static IReadOnlyDictionary<string, IReadOnlyCollection<string>> References(Dictionary<string, Node> graph) => graph.Values.GroupBy(n => n.AbsoluteProject).ToDictionary(g => g.Key, g => (IReadOnlyCollection<string>)g.SelectMany(n => n.AbsoluteReferences).Distinct(StringComparer.Ordinal).ToArray(), StringComparer.Ordinal);
    private static void Validate(ModuleCatalog catalog, Dictionary<string, Node> graph) => BoundaryValidator.Validate(catalog, References(graph), requireCompleteGraph: false);
    private async Task<Dictionary<string, Node>> EvaluateAsync(string evaluationRoot, ModuleCatalog catalog, PlanningRequest request, CancellationToken token, bool boundariesOnly = false, List<string>? diagnostics = null, bool inspectPreparedOutputs = true, EvaluationPurpose purpose = EvaluationPurpose.Current)
    {
        var graph = new Dictionary<string, Node>(StringComparer.Ordinal);
        var pending = new Queue<(string Path, ImmutableDictionary<string, string> Properties)>();
        var evaluated = new HashSet<string>(StringComparer.Ordinal);
        var entryRoutes = new HashSet<string>(StringComparer.Ordinal);
        ImmutableDictionary<string, string> defaults = request.Properties.WithComparers(StringComparer.OrdinalIgnoreCase).SetItem("Configuration", request.Configuration);
        if (request.Runtime is not null)
        {
            defaults = defaults.SetItem("RuntimeIdentifier", request.Runtime);
        }

        ImmutableDictionary<string, string> IsolateBuildOutputs(string path, ImmutableDictionary<string, string> properties)
        {
            if (request.IsolateVariantOutputs)
            {
                // Redirecting Base*OutputPath must not admit conventional bootstrap bin/obj
                // into SDK default globs. Keep caller exclusions and make inheritance idempotent.
                string excludes = string.Join(";", (properties.GetValueOrDefault("DefaultItemExcludesInProjectFolder") ?? "")
                    .Split(';', StringSplitOptions.RemoveEmptyEntries).Concat(["bin/**", "obj/**"]).Distinct(StringComparer.Ordinal));
                properties = properties.SetItem("DefaultItemExcludesInProjectFolder", excludes);
                // Generated paths must never become part of a child's variant identity.
                properties = properties.Remove("BaseOutputPath").Remove("BaseIntermediateOutputPath").Remove("OutputPath").Remove("IntermediateOutputPath");
                string identity = Relative(path) + "\n" + PropertyKey(properties.Remove("TargetFramework"));
                string directory = Path.Combine(evaluationRoot, "artifacts", "build", "variants", Fingerprint.Hash(identity));
                string relative = Path.GetRelativePath(Path.GetDirectoryName(path)!, directory).Replace('\\', '/');
                return properties.SetItem("BaseOutputPath", relative + "/bin/")
                    .SetItem("BaseIntermediateOutputPath", relative + "/obj/");
            }
            return catalog.Projects[path].ModuleId == "build"
                ? properties.SetItem("BaseOutputPath", "bin/planned/").SetItem("BaseIntermediateOutputPath", "obj/planned/") : properties;
        }
        foreach (ModuleProject? project in catalog.Projects.Values
            .Where(project => !request.BuildAll || request.Roots.IsDefaultOrEmpty || request.Roots.Contains(Relative(project.Path), StringComparer.Ordinal))
            .OrderBy(p => p.Path, StringComparer.Ordinal))
        {
            ImmutableDictionary<string, string> entryProperties = IsolateBuildOutputs(project.Path, defaults);
            entryRoutes.Add(project.Path + "|" + PropertyKey(entryProperties));
            pending.Enqueue((project.Path, entryProperties));
        }

        ImmutableDictionary<string, string> ReferenceProperties(ImmutableDictionary<string, string> properties)
        {
            properties = properties.Remove("TargetFramework");
            return request.IsolateVariantOutputs ? properties.Remove("OutputPath").Remove("IntermediateOutputPath")
                .Remove("AppendTargetFrameworkToOutputPath").Remove("AppendRuntimeIdentifierToOutputPath") : properties;
        }
        var referenceVariants = new Dictionary<string, List<(string Path, ImmutableDictionary<string, string> Properties, bool Deploy)>>();
        while (pending.TryDequeue(out (string Path, ImmutableDictionary<string, string> Properties) work))
        {
            ModuleProject project = catalog.Projects[work.Path]; ImmutableDictionary<string, string> properties = work.Properties;
            string evaluationId = project.Path + "|" + PropertyKey(properties);
            if (!evaluated.Add(evaluationId))
            {
                continue;
            }

            if (evaluated.Count > catalog.Projects.Count * 64)
            {
                throw new InvalidDataException("Unbounded project property variants");
            }

            try
            {
                if (request.BuildAll && !request.NoRestore && !boundariesOnly)
                {
                    // Resolve package-provided imports before measuring the variant. Each
                    // queued project gets its own isolated SDK metadata, never compilation.
                    await RunAsync(dotnetPath, evaluationRoot, token, new[] { "restore", project.Path, "--no-dependencies", "-p:NoBuild=true", "-p:BuildProjectReferences=false", "-p:LumyteNativeSkip=true" }
                        .Concat(properties.Select(property => Execution.MSBuildWorker.PropertyArgument(property.Key, property.Value))).ToArray());
                }
                JsonElement outer = await EvaluateFrameworksAsync(evaluationRoot, project.Path, properties, token).ConfigureAwait(false);
                string frameworks = properties.GetValueOrDefault("TargetFramework") ?? Prop(outer, "TargetFrameworks"); if (frameworks.Length == 0)
                {
                    frameworks = Prop(outer, "TargetFramework");
                }

                if (frameworks.Length == 0)
                {
                    throw new InvalidDataException($"No target framework: {project.Path}");
                }

                foreach (string tfm in frameworks.Split(';', StringSplitOptions.RemoveEmptyEntries))
                {
                    ImmutableDictionary<string, string> effective = properties.SetItem("TargetFramework", tfm);
                    if (request.IsolateVariantOutputs)
                    {
                        string configuration = effective.GetValueOrDefault("Configuration", request.Configuration);
                        string runtime = effective.GetValueOrDefault("RuntimeIdentifier", Prop(outer, "RuntimeIdentifier"));
                        string suffix = configuration + "/" + tfm + (runtime.Length == 0 ? "" : "/" + runtime) + "/";
                        effective = effective.SetItem("OutputPath", effective["BaseOutputPath"] + suffix)
                            .SetItem("IntermediateOutputPath", effective["BaseIntermediateOutputPath"] + suffix)
                            .SetItem("AppendTargetFrameworkToOutputPath", "false").SetItem("AppendRuntimeIdentifierToOutputPath", "false");
                    }
                    JsonElement data;
                    string[] importedFiles;
                    try { (data, importedFiles) = await EvaluateVariantAsync(evaluationRoot, project.Path, effective, boundariesOnly, token).ConfigureAwait(false); }
                    catch (Exception error) when (diagnostics is not null && error is not OperationCanceledException) { diagnostics.Add($"Evaluation failed: {project.Path} [{PropertyKey(effective)}]: {error.Message}"); continue; }
                    string projectPath = Relative(project.Path); string variant = PropertyKey(effective);
                    var referenceProperties = new List<(string Path, ImmutableDictionary<string, string> Properties, bool Deploy)>();
                    var inputs = new HashSet<string>(StringComparer.Ordinal) { projectPath };
                    var noneInputs = new HashSet<string>(StringComparer.Ordinal);
                    var opaqueNativeInputs = new List<string>();
                    var imports = new HashSet<string>(StringComparer.Ordinal);
                    var explicitInputs = new HashSet<string>(StringComparer.Ordinal) { projectPath };
                    string managedOutput = Prop(data, "TargetDir") is { Length: > 0 } targetDirectory
                        && Prop(data, "TargetFileName") is { Length: > 0 } targetFile
                        ? Relative(Path.GetFullPath(Path.Combine(targetDirectory, targetFile), Path.GetDirectoryName(project.Path)!)) : "";
                    string assetsFile = Prop(data, "ProjectAssetsFile");
                    string? assetsPath = assetsFile.Length == 0 ? null : Path.GetFullPath(assetsFile, Path.GetDirectoryName(project.Path)!);
                    RestoredPackageInputs? packageInputs = assetsPath is not null && File.Exists(assetsPath) ? RestoredPackageInputs.Read(assetsPath) : null;
                    var refs = new List<string>();
                    foreach (string itemType in _inputItems)
                    {
                        foreach (JsonElement item in Items(data, itemType))
                        {
                            string? path = item.TryGetProperty("FullPath", out JsonElement full) ? full.GetString() : null;
                            path ??= Path.GetFullPath(item.GetProperty("Identity").GetString()!, Path.GetDirectoryName(project.Path)!);
                            string itemRelative = Relative(path);
                            // Analyzer packages commonly expose their own TargetPath as None.
                            // That is a distribution projection of this producer's output,
                            // not a source input that appears only after a previous build.
                            if (itemType == "None" && itemRelative == managedOutput
                                && item.TryGetProperty("Pack", out JsonElement pack)
                                && string.Equals(pack.GetString(), "true", StringComparison.OrdinalIgnoreCase))
                            { continue; }
                            // Packaging inventories are consumed by Pack, not deployed by Build.
                            // Keep them in inputs so their bytes still invalidate the plan key.
                            bool packOnly = itemType == "None"
                                && item.TryGetProperty("Pack", out JsonElement packMetadata)
                                && string.Equals(packMetadata.GetString(), "true", StringComparison.OrdinalIgnoreCase)
                                && item.TryGetProperty("PackagePath", out JsonElement packagePath)
                                && !string.IsNullOrWhiteSpace(packagePath.GetString())
                                && new[] { "CopyToOutputDirectory", "CopyToPublishDirectory" }.All(name =>
                                    !item.TryGetProperty(name, out JsonElement copy)
                                    || string.IsNullOrEmpty(copy.GetString())
                                    || string.Equals(copy.GetString(), "Never", StringComparison.OrdinalIgnoreCase));
                            bool managedAsset = itemType is "None" or "Content" && IsManagedAssembly(path);
                            bool restoredAsset = itemType is "None" or "Content" && packageInputs?.Contains(path) == true;
                            if (!managedAsset && !restoredAsset && !packOnly && itemType is "None" or "Content" && itemRelative.StartsWith("artifacts/", StringComparison.Ordinal)
                                && itemRelative != managedOutput
                                && new[] { ".dll", ".so", ".a", ".dylib", ".lib" }.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
                            {
                                opaqueNativeInputs.Add(itemRelative);
                            }
                            if (itemType == "Reference" && !File.Exists(path))
                            {
                                if (item.TryGetProperty("HintPath", out JsonElement hint) && hint.GetString() is { Length: > 0 } h)
                                {
                                    path = Path.GetFullPath(h, Path.GetDirectoryName(project.Path)!);
                                }
                                else
                                {
                                    continue;
                                }
                            }
                            if (itemType == "ProjectReference")
                            {
                                if (!catalog.Projects.ContainsKey(path))
                                {
                                    string message = $"{(File.Exists(path) ? "Unowned dependency" : "Missing/stale project reference")}: {projectPath} -> {path}";
                                    if (diagnostics is null)
                                    {
                                        throw new InvalidDataException(message);
                                    }

                                    diagnostics.Add(message); continue;
                                }
                                ImmutableDictionary<string, string> inherited = properties;
                                string Metadata(string name) => item.TryGetProperty(name, out JsonElement value) ? value.GetString() ?? "" : "";
                                foreach (string name in Metadata("GlobalPropertiesToRemove").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                                {
                                    inherited = inherited.Remove(name);
                                }

                                foreach (string? name in new[] { "SetConfiguration", "SetPlatform", "SetTargetFramework", "AdditionalProperties" })
                                {
                                    foreach (string assignment in Metadata(name).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                                    {
                                        int split = assignment.IndexOf('='); if (split <= 0)
                                        {
                                            throw new InvalidDataException($"Invalid {name}: {assignment}");
                                        }

                                        inherited = inherited.SetItem(assignment[..split], assignment[(split + 1)..]);
                                    }
                                }

                                inherited = IsolateBuildOutputs(path, inherited);
                                referenceProperties.Add((path, inherited, !Metadata("ReferenceOutputAssembly").Trim().Equals("false", StringComparison.OrdinalIgnoreCase)
                                    && !Metadata("Private").Trim().Equals("false", StringComparison.OrdinalIgnoreCase)
                                    && !Metadata("OutputItemType").Trim().Equals("Analyzer", StringComparison.OrdinalIgnoreCase))); pending.Enqueue((path, inherited));
                                refs.Add(path);
                            }
                            else if (managedAsset || restoredAsset || packOnly || !ModuleCatalog.Excluded(Relative(path),
                                excludeTestResults: itemType == "None" && !new[] { "CopyToOutputDirectory", "CopyToPublishDirectory" }.Any(name =>
                                    item.TryGetProperty(name, out JsonElement copy) && copy.GetString() is "Always" or "PreserveNewest" or "IfDifferent")))
                            {
                                string relative = Relative(path); inputs.Add(relative);
                                (itemType == "None" ? noneInputs : explicitInputs).Add(relative);
                            }
                        }
                    }

                    foreach (string import in Prop(data, "MSBuildAllProjects").Split(';', StringSplitOptions.RemoveEmptyEntries)) { string relative = Relative(Path.GetFullPath(import, Path.GetDirectoryName(project.Path)!)); if (!IsGeneratedImport(relative)) { inputs.Add(relative); explicitInputs.Add(relative); } imports.Add(relative); }
                    // The same effective-property evaluation also captures every actual SDK import.
                    foreach (string path in importedFiles)
                    {
                        string relative = Relative(path);
                        if (!IsGeneratedImport(relative)) { inputs.Add(relative); explicitInputs.Add(relative); }
                        imports.Add(relative);
                    }
                    foreach (string definition in catalog.Definitions)
                    {
                        inputs.Add(Relative(definition));
                    }

                    foreach (string? name in new[] { "global.json", "NuGet.Config", "nuget.config", "Directory.Packages.props" })
                    {
                        string path = Path.Combine(evaluationRoot, name); if (File.Exists(path))
                        {
                            inputs.Add(Relative(path));
                        }
                    }
                    IEnumerable<EvaluatedNativeItem> nativeItems = _nativeItems.SelectMany(kind => Items(data, kind).Select(item => new EvaluatedNativeItem(kind, item.GetProperty("Identity").GetString()!, item.EnumerateObject().Where(p => !_builtinMetadata.Contains(p.Name)).ToDictionary(p => p.Name, p => p.Value.GetString() ?? "", StringComparer.Ordinal))));
                    IReadOnlyList<NativeBuildDefinition> natives = boundariesOnly ? [] : NativeDeclarationReader.Read(evaluationRoot, project.Path, Prop(data, "Configuration"), Prop(data, "RuntimeIdentifier") is { Length: > 0 } nativeRuntime ? nativeRuntime : null, nativeItems, hasLinkConsumer: Prop(data, "PublishAot").Equals("true", StringComparison.OrdinalIgnoreCase) || Prop(data, "WasmBuildNative").Equals("true", StringComparison.OrdinalIgnoreCase));
                    var coveredImports = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    // Old revisions contribute structural items/imports/reference edges, not
                    // executable adapter discovery. Calling current adapters on snapshots can
                    // provision tools or reject a declaration that the current change removes.
                    // Current native definitions still supply precise content/compilation keys;
                    // removed adapter-only inputs retain conservative unknown-input handling.
                    if (!boundariesOnly && purpose == EvaluationPurpose.Current && adapter is not null)
                    {
                        System.Text.Json.Nodes.JsonNode enriched = System.Text.Json.Nodes.JsonNode.Parse(data.GetRawText())!;
                        enriched["Properties"]!["MSBuildAllProjects"] = string.Join(";", imports.Select(import => Path.GetFullPath(import, evaluationRoot)));
                        JsonElement adapterEvaluation = JsonSerializer.SerializeToElement(enriched);
                        foreach (string import in adapter.GetInactiveImports(adapterEvaluation))
                        {
                            ValidateSourcePath(import);
                            if (imports.Contains(import)) { coveredImports.Add(import); }
                        }
                        natives = await adapter.ResolveDeclaredAsync(natives, token);
                        IReadOnlyList<NativeBuildDefinition> adapted = await adapter.ReadAsync(evaluationRoot, project.Path, effective, adapterEvaluation, token);
                        foreach (NativeBuildDefinition definition in adapted)
                        {
                            if (definition.Options.TryGetValue("CoveredImports", out string? covered))
                            {
                                foreach (string import in JsonSerializer.Deserialize<string[]>(covered) ?? [])
                                { coveredImports.Add(Relative(Path.GetFullPath(import, evaluationRoot))); }
                            }
                        }
                        natives = natives.Concat(adapted).ToArray();
                    }
                    // SDK None globs describe content ownership, not compilation. Runtime-only
                    // native sources affect deployment and validation, not managed compilation.
                    // Explicit compiler/generator/resource/additional inputs always win.
                    var runtimeOnlyInputs = natives.Where(n => n.Outputs.Count > 0 && n.Outputs.All(o => o.Usage.All(u => u is "Runtime" or "Pack" or "Publish"))).SelectMany(NativeBuildWorker.CollectInputFiles).Select(Relative).ToHashSet(StringComparer.Ordinal);
                    var compilationNativeInputs = natives.Where(n => n.Outputs.Any(o => o.Usage.Any(u => u is "Compile" or "Link"))).SelectMany(NativeBuildWorker.CollectInputFiles).Select(Relative).ToHashSet(StringComparer.Ordinal);
                    inputs.ExceptWith(runtimeOnlyInputs.Where(p => noneInputs.Contains(p) && !explicitInputs.Contains(p) && !compilationNativeInputs.Contains(p)));
                    var outputs = new[] { Prop(data, "TargetDir"), Prop(data, "IntermediateOutputPath") }.Where(p => p.Length > 0).Select(p => Relative(Path.GetFullPath(p, Path.GetDirectoryName(project.Path)!)).TrimEnd('/')).Distinct().ToImmutableArray();
                    var node = new Node(projectPath + "|" + variant, projectPath, project.Path, variant, tfm, inputs, refs, [], outputs, Prop(data, "IsTestProject").Equals("true", StringComparison.OrdinalIgnoreCase), Prop(data, "LumyteTestCategory") is { Length: > 0 } category ? category : "Cpu");
                    node.IsEntryRoute = entryRoutes.Contains(evaluationId);
                    var coveredNativePaths = new HashSet<string>(StringComparer.Ordinal);
                    foreach (NativeBuildDefinition native in natives)
                    {
                        if (native.Options.TryGetValue("OriginalOutputs", out string? originalOutputs))
                        {
                            foreach (string path in JsonSerializer.Deserialize<string[]>(originalOutputs) ?? throw new InvalidDataException("Invalid original native outputs."))
                            {
                                ValidateSourcePath(path);
                                coveredNativePaths.Add(path);
                            }
                        }
                        if (purpose == EvaluationPurpose.Historical) { continue; }
                        NativeBuildDefinition prepared = NativeBuildWorker.Rebase(native, _root);
                        if (File.Exists(Path.Combine(NativeBuildWorker.GetOutputDirectory(prepared), "native-outputs.json")))
                        {
                            try
                            {
                                NativeBuildResult result = NativeBuildWorker.ReadResult(prepared);
                                foreach (string path in result.Artifacts.Values.Concat(result.Outputs.Where(output => output.Path is not null).Select(output => output.Path!)))
                                { coveredNativePaths.Add(Path.GetRelativePath(_root, path).Replace('\\', '/')); }
                            }
                            catch (InvalidOperationException error) when (error.Message.StartsWith("Staged native inventory file is missing:", StringComparison.Ordinal))
                            {
                                // Readiness below will schedule the missing declared producer.
                                // An incomplete inventory does not authorize opaque assets.
                            }
                        }
                    }
                    foreach (JsonElement requirement in Items(data, "LumyteNativeRequirement"))
                    {
                        bool active = !requirement.TryGetProperty("Active", out JsonElement activeValue) || !string.Equals(activeValue.GetString(), "false", StringComparison.OrdinalIgnoreCase);
                        string producer = requirement.GetProperty("Identity").GetString()!;
                        if (active && !natives.Any(native => native.Id == producer))
                        { node.UnsupportedReasons.Add("Declared native requirement has no producer: " + producer); }
                    }
                    node.UnsupportedReasons.AddRange(opaqueNativeInputs.Where(path => !coveredNativePaths.Contains(path))
                        .Select(path => "Opaque native asset has no declared producer: " + path));
                    if (!coveredImports.Contains("tools/shaders/Slang.targets") && Items(data, "SlangShader").Any())
                    {
                        node.UnsupportedReasons.Add("SlangShader requires a declared shader toolchain adapter");
                    }
                    string referencesIdentity = JsonSerializer.Serialize(Items(data, "ProjectReference").Select(item => new
                    {
                        Path = Relative(Path.GetFullPath(item.GetProperty("FullPath").GetString()!)),
                        Metadata = item.EnumerateObject().Where(property => !_builtinMetadata.Contains(property.Name))
                            .OrderBy(property => property.Name, StringComparer.Ordinal).ToDictionary(property => property.Name,
                                property => (property.Value.GetString() ?? "").Replace(evaluationRoot, "{root}", StringComparison.Ordinal)),
                    }));
                    node.CompilerIdentity = string.Join("\n", _compilerProperties.Select(name => name + "=" + Prop(data, name))) + "\nProjectReferences=" + referencesIdentity;
                    node.EvaluationItems = data.GetProperty("Items").GetRawText(); node.Properties = effective; node.WorkerProperties = effective.SetItem("Configuration", Prop(data, "Configuration")).SetItem("RuntimeIdentifier", Prop(data, "RuntimeIdentifier")); node.Native.AddRange(natives);
                    foreach (NativeBuildDefinition native in natives.Where(definition => definition.Outputs.Any(output => output.Usage.Any(usage => usage is "Compile" or "Link" or "Resource"))))
                    {
                        if (purpose == EvaluationPurpose.Historical)
                        {
                            // Only the presence of a compiler input is needed for old-side impact propagation.
                            node.NativeCompilationKeys.Add("historical:" + native.Id);
                            continue;
                        }
                        string nativeKey = NativeBuildWorker.GetInputKey(native);
                        node.NativeCompilationKeys.Add(nativeKey);
                        if (!native.Outputs.Any(output => output.Usage.Any(usage => usage is "Compile" or "Link"))) { continue; }
                        if (!inspectPreparedOutputs)
                        {
                            continue;
                        }
                        NativeBuildDefinition prepared = NativeBuildWorker.Rebase(native, _root);
                        try
                        {
                            if (NativeBuildWorker.GetInputKey(prepared) != nativeKey)
                            {
                                node.PreparationKeys.Add(nativeKey);
                                continue;
                            }
                            NativeBuildWorker.ReadResult(prepared);
                        }
                        catch (IOException error) when (error is FileNotFoundException or DirectoryNotFoundException)
                        {
                            node.PreparationKeys.Add(nativeKey);
                        }
                        catch (InvalidOperationException error) when (error.Message.StartsWith("Staged native inventory file is missing:", StringComparison.Ordinal))
                        {
                            node.PreparationKeys.Add(nativeKey);
                        }
                    }
                    graph.Add(node.Id, node); referenceVariants.Add(node.Id, referenceProperties);
                }
            }
            catch (Exception error) when (diagnostics is not null && error is not OperationCanceledException) { diagnostics.Add($"Evaluation failed: {project.Path} [{PropertyKey(properties)}]: {error.Message}"); }
        }
        foreach (Node node in graph.Values)
        {
            foreach ((string Path, ImmutableDictionary<string, string> Properties, bool Deploy) reference in referenceVariants[node.Id])
            {
                Node[] candidates = graph.Values.Where(n => n.AbsoluteProject == reference.Path && PropertyKey(ReferenceProperties(n.Properties)) == PropertyKey(ReferenceProperties(reference.Properties)) && (!reference.Properties.TryGetValue("TargetFramework", out string? explicitTfm) || n.Tfm == explicitTfm)).ToArray();
                Node? match = candidates.SingleOrDefault(n => n.Tfm == node.Tfm) ?? (candidates.Length == 1 ? candidates[0] : null);
                if (match is null)
                {
                    string message = $"Unresolved/ambiguous evaluated reference {node.Project} -> {reference.Path} [{PropertyKey(reference.Properties)}] ({node.Tfm})";
                    if (diagnostics is null)
                    {
                        throw new InvalidDataException(message);
                    }

                    diagnostics.Add(message); continue;
                }
                node.Dependencies.Add(match.Id);
                if (reference.Deploy) { node.DeploymentDependencies.Add(match.Id); }
            }
        }

        if (!boundariesOnly)
        {
            var outputs = new Dictionary<string, string>(StringComparer.Ordinal);
            var aliases = new Dictionary<string, string>(StringComparer.Ordinal);
            var visiting = new HashSet<string>(StringComparer.Ordinal);
            async Task<string> CanonicalizeAsync(string id)
            {
                if (aliases.TryGetValue(id, out string? known))
                {
                    return known;
                }

                if (!visiting.Add(id))
                {
                    throw new InvalidDataException($"Dependency cycle: {id}");
                }

                Node node = graph[id]; var dependencies = new List<string>();
                var deployment = new HashSet<string>(StringComparer.Ordinal);
                foreach (string dependency in node.Dependencies)
                {
                    string canonical = await CanonicalizeAsync(dependency);
                    dependencies.Add(canonical);
                    if (node.DeploymentDependencies.Contains(dependency)) { deployment.Add(canonical); }
                }
                node.DeploymentDependencies.Clear(); node.DeploymentDependencies.UnionWith(deployment);

                node.Dependencies.Clear(); node.Dependencies.AddRange(dependencies.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
                string[] collisions = node.Outputs.Where(outputs.ContainsKey).Select(p => outputs[p]).Distinct(StringComparer.Ordinal).ToArray();
                if (collisions.Length > 0)
                {
                    Node owner = graph[collisions[0]];
                    bool equivalent = collisions.Length == 1 && owner.AbsoluteProject == node.AbsoluteProject && owner.Tfm == node.Tfm
                        && owner.Outputs.SequenceEqual(node.Outputs) && owner.Inputs.SetEquals(node.Inputs)
                        && owner.Dependencies.SequenceEqual(node.Dependencies) && owner.DeploymentDependencies.SetEquals(node.DeploymentDependencies) && owner.IsTest == node.IsTest && owner.Category == node.Category
                        && owner.CompilerIdentity == node.CompilerIdentity && owner.EvaluationItems == node.EvaluationItems && JsonSerializer.Serialize(owner.Native) == JsonSerializer.Serialize(node.Native);
                    string[] differing = node.Properties.Keys.Union(owner.Properties.Keys, StringComparer.OrdinalIgnoreCase)
                        .Where(p => node.Properties.GetValueOrDefault(p) != owner.Properties.GetValueOrDefault(p)).Order(StringComparer.OrdinalIgnoreCase).ToArray();
                    if (equivalent && differing.Length > 0)
                    {
                        async Task<string> ValuesAsync(Node candidate)
                        {
                            if (differing.Any(n => n.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_')))
                            {
                                throw new InvalidDataException("Invalid MSBuild property name");
                            }

                            string[] args = new[] { "msbuild", candidate.AbsoluteProject, "-nologo", "-getProperty:MSBuildProjectFullPath," + string.Join(',', differing) }
                                .Concat(candidate.Properties.Select(p => Execution.MSBuildWorker.PropertyArgument(p.Key, p.Value))).ToArray();
                            using var json = JsonDocument.Parse(await RunAsync(dotnetPath, evaluationRoot, token, args));
                            JsonElement properties = json.RootElement.GetProperty("Properties");
                            return JsonSerializer.Serialize(differing.Select(p => properties.GetProperty(p).GetString()).ToArray());
                        }
                        equivalent = await ValuesAsync(node) == await ValuesAsync(owner);
                    }
                    if (!equivalent)
                    {
                        throw new InvalidDataException($"Conflicting variant output {node.Outputs.First(p => outputs.ContainsKey(p))}: {owner.Id} and {node.Id}; isolate bin and obj by variant");
                    }

                    aliases[id] = owner.Id;
                }
                else
                {
                    aliases[id] = id;
                    foreach (string output in node.Outputs)
                    {
                        outputs[output] = id;
                    }
                }
                visiting.Remove(id); return aliases[id];
            }
            foreach (string? id in graph.Values.OrderBy(n => n.Properties.Count).ThenBy(n => n.Id, StringComparer.Ordinal).Select(n => n.Id).ToArray())
            {
                await CanonicalizeAsync(id);
            }

            foreach (KeyValuePair<string, string> alias in aliases.Where(p => p.Key != p.Value))
            {
                graph.Remove(alias.Key);
            }
        }
        return graph;
        string Relative(string path) => Path.GetRelativePath(evaluationRoot, path).Replace('\\', '/');
    }
    private static string PropertyKey(IEnumerable<KeyValuePair<string, string>> properties) => string.Join(";", properties.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase).Select(p => p.Key + "=" + p.Value));
    private static string EscapeProperty(string value) => value.Replace("%", "%25", StringComparison.Ordinal).Replace(";", "%3B", StringComparison.Ordinal);
    private async Task<JsonElement> EvaluateFrameworksAsync(string evaluationRoot, string project,
        IReadOnlyDictionary<string, string> properties, CancellationToken token)
    {
        // Outer evaluation needs only framework/runtime selection, not serialized item metadata.
        string[] args = new[] { "msbuild", project, "-nologo", "-getProperty:TargetFramework,TargetFrameworks,RuntimeIdentifier" }
            .Concat(properties.Select(property => Execution.MSBuildWorker.PropertyArgument(property.Key, property.Value))).ToArray();
        using var document = JsonDocument.Parse(await RunAsync(dotnetPath, evaluationRoot, token, args).ConfigureAwait(false));
        return document.RootElement.Clone();
    }

    private async Task<(JsonElement Data, string[] Imports)> EvaluateVariantAsync(string evaluationRoot, string project,
        IReadOnlyDictionary<string, string> properties, bool boundariesOnly, CancellationToken token)
    {
        Task<JsonElement> evaluation = EvaluateProjectAsync(evaluationRoot, project, properties, token);
        Task<string[]> imports = boundariesOnly ? Task.FromResult(Array.Empty<string>()) : ReadImportsAsync();
        // Both commands evaluate only; neither runs targets or restores. Always join both
        // before allowing adapters, another restore, or caller cleanup to mutate state.
        await Task.WhenAll(evaluation, imports).ConfigureAwait(false);
        return (await evaluation.ConfigureAwait(false), await imports.ConfigureAwait(false));

        async Task<string[]> ReadImportsAsync()
        {
            string path = Path.GetTempFileName();
            try
            {
                string[] args = new[] { "msbuild", project, "-nologo", "-preprocess:" + path }
                    .Concat(properties.Select(property => Execution.MSBuildWorker.PropertyArgument(property.Key, property.Value))).ToArray();
                await RunAsync(dotnetPath, evaluationRoot, token, args).ConfigureAwait(false);
                return File.ReadAllLines(path).Select(line => line.Trim())
                    .Where(line => Path.IsPathFullyQualified(line) && File.Exists(line)).ToArray();
            }
            finally { File.Delete(path); }
        }
    }

    /// <summary>Performs evaluate project asynchronously, observing cancellation.</summary>
    /// <param name="evaluationRoot">The evaluation root used by this operation.</param>
    /// <param name="project">The project used by this operation.</param>
    /// <param name="properties">The properties used by this operation.</param>
    /// <param name="token">The cancellation request for this operation.</param>
    public async Task<JsonElement> EvaluateProjectAsync(string evaluationRoot, string project, IReadOnlyDictionary<string, string> properties, CancellationToken token = default)
    {
        string[] baseProperties = ["Configuration", "RuntimeIdentifier", "PublishAot", "WasmBuildNative", "TargetFramework", "TargetFrameworks", "MSBuildAllProjects", "TargetDir", "TargetFileName", "ProjectAssetsFile", "IntermediateOutputPath", "IsTestProject", "LumyteTestCategory"];
        string[] queryProperties = baseProperties.Concat(_compilerProperties).Concat(adapter?.EvaluationPropertyNames ?? [])
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        foreach (string name in queryProperties)
        {
            if (string.IsNullOrEmpty(name) || name.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not '_' and not '.'))
            { throw new ArgumentException("Invalid adapter evaluation property name."); }
        }
        var args = new List<string> { "msbuild", project, "-nologo", "-getProperty:" + string.Join(',', queryProperties), "-getItem:" + string.Join(',', _inputItems.Concat(_nativeItems)) };
        args.AddRange(properties.Select(p => Execution.MSBuildWorker.PropertyArgument(p.Key, p.Value)));
        string result = await RunAsync(dotnetPath, evaluationRoot, token, args.ToArray());
        using var document = JsonDocument.Parse(result); return document.RootElement.Clone();
    }
    private static bool IsGeneratedImport(string path) => !Path.IsPathRooted(path) && !path.StartsWith("../", StringComparison.Ordinal)
        && path.Split('/').Any(segment => segment is "bin" or "obj" or "artifacts");
    private static readonly string[] _compilerProperties = ["DefineConstants", "LangVersion", "Nullable", "Optimize", "AllowUnsafeBlocks", "CheckForOverflowUnderflow", "WarningLevel", "TreatWarningsAsErrors", "WarningsAsErrors", "WarningsNotAsErrors", "NoWarn", "DebugType", "DebugSymbols", "Deterministic", "PlatformTarget", "Prefer32Bit", "Features", "AnalysisLevel", "AnalysisMode", "EnableNETAnalyzers", "EnforceCodeStyleInBuild", "GenerateDocumentationFile"];
    private static readonly string[] _nativeItems = ["LumyteCargoBuild", "LumyteCMakeBuild", "LumytePythonBuild", "LumyteNativeInput", "LumyteNativeOutput", "LumyteNativeEnvironment"];
    private static readonly HashSet<string> _builtinMetadata = new(["Identity", "FullPath", "RootDir", "Filename", "Extension", "RelativeDir", "Directory", "RecursiveDir", "ModifiedTime", "CreatedTime", "AccessedTime", "DefiningProjectFullPath", "DefiningProjectDirectory", "DefiningProjectName", "DefiningProjectExtension"], StringComparer.Ordinal);
    private static readonly string[] _inputItems = ["ProjectReference", "Compile", "AdditionalFiles", "Analyzer", "EmbeddedResource", "Content", "None", "Reference", "LumyteBuildInput", "LumyteNativeRequirement", "SlangShader"];
    private static string Prop(JsonElement data, string name) => data.GetProperty("Properties").TryGetProperty(name, out JsonElement value) ? value.GetString() ?? "" : "";
    private static IEnumerable<JsonElement> Items(JsonElement data, string name) => data.GetProperty("Items").TryGetProperty(name, out JsonElement items) ? items.EnumerateArray() : [];
    private enum EvaluationPurpose { Current, Historical }
    private sealed record Node(string Id, string Project, string AbsoluteProject, string Variant, string Tfm, HashSet<string> Inputs, List<string> AbsoluteReferences, List<string> Dependencies, ImmutableArray<string> Outputs, bool IsTest, string Category)
    {
        public bool IsEntryRoute { get; set; }
        public List<string> UnsupportedReasons { get; } = [];
        public HashSet<string> DeploymentDependencies { get; } = new(StringComparer.Ordinal);
        public bool NeedsPreparation => PreparationKeys.Count > 0;
        public HashSet<string> PreparationKeys { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, string> PreparationFailures { get; } = new(StringComparer.Ordinal);
        public HashSet<string> NativeCompilationKeys { get; } = new(StringComparer.Ordinal);
        public string EvaluationItems { get; set; } = "";
        public string CompilerIdentity { get; set; } = "";
        public ImmutableDictionary<string, string> WorkerProperties { get; set; } = ImmutableDictionary<string, string>.Empty;
        public ImmutableDictionary<string, string> Properties { get; set; } = ImmutableDictionary<string, string>.Empty;
        public List<NativeBuildDefinition> Native { get; } = [];
    }
    internal static async Task<string> RunAsync(string executable, string directory, CancellationToken token, params string[] args)
    {
        var info = new ProcessStartInfo(executable) { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false }; foreach (string arg in args)
        {
            info.ArgumentList.Add(arg);
        }

        using Process process = Process.Start(info) ?? throw new IOException($"Cannot start {executable}");
        Task<string> output = process.StandardOutput.ReadToEndAsync(token); Task<string> error = process.StandardError.ReadToEndAsync(token);
        try { await process.WaitForExitAsync(token); } catch { if (!process.HasExited) { process.Kill(true); await process.WaitForExitAsync(CancellationToken.None); } throw; }
        string stdout = await output; string stderr = await error; if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"{executable} exited {process.ExitCode}: {stderr}\n{stdout}");
        }

        return stdout;
    }
}
