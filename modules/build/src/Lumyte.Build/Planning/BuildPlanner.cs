using System.Collections.Immutable;
using System.Diagnostics;
using System.Text.Json;
using Lumyte.Build.Modules;
using Lumyte.Build.Native;

namespace Lumyte.Build.Planning;

/// <summary>Evaluates modules and project variants to select affected work and required dependencies.</summary>
/// <param name="root">The repository root used to resolve and validate paths.</param>
/// <param name="dotnetPath">The selected dotnet executable for the pinned SDK.</param>
public sealed class BuildPlanner(string root, string dotnetPath) : IBuildPlanner
{
    private readonly string _root = Path.GetFullPath(root);
    /// <summary>Performs check boundaries asynchronously, observing cancellation.</summary>
    /// <param name="token">The cancellation request for this operation.</param>
    public async Task CheckBoundariesAsync(CancellationToken token = default)
    {
        var catalog = ModuleCatalog.Load(_root);
        var diagnostics = new List<string>();
        Dictionary<string, Node> graph = await EvaluateAsync(_root, catalog, new("HEAD", "HEAD", false, MissingArtifactPolicy.BuildMissing), token, true, diagnostics);
        diagnostics.AddRange(BoundaryValidator.GetViolations(catalog, References(graph)));
        if (diagnostics.Count > 0)
        {
            throw new InvalidDataException("Boundary check failed:\n" + string.Join("\n", diagnostics.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)));
        }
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

        string head = (await Git(_root, cancellationToken, "rev-parse", "--verify", request.HeadRef + "^{commit}")).Trim();
        string current = (await Git(_root, cancellationToken, "rev-parse", "HEAD")).Trim();
        if (request.IncludeWorkingTree && head != current)
        {
            throw new InvalidOperationException("Working tree can only be included for current HEAD");
        }

        string @base = (await Git(_root, cancellationToken, "merge-base", request.BaseRef, head)).Trim();
        string toolchain = (await RunAsync(dotnetPath, _root, cancellationToken, "--version")).Trim();
        string? baseSnapshot = null, headSnapshot = null;
        try
        {
            string evaluationRoot = _root;
            if (!request.IncludeWorkingTree) { headSnapshot = await SnapshotAsync(head, cancellationToken); evaluationRoot = headSnapshot; }
            var catalog = ModuleCatalog.Load(evaluationRoot);
            Dictionary<string, Node> graph = await EvaluateAsync(evaluationRoot, catalog, request, cancellationToken); Validate(catalog, graph);
            baseSnapshot = await SnapshotAsync(@base, cancellationToken);
            Dictionary<string, Node> oldGraph;
            // Initial adoption may introduce module definitions. In that case all head nodes are affected.
            bool oldDefinitions = ModuleCatalog.Files(baseSnapshot, "*.slnx").Any(p => File.ReadAllText(p).Contains("Lumyte.Module", StringComparison.Ordinal));
            if (oldDefinitions) { var oldCatalog = ModuleCatalog.Load(baseSnapshot); oldGraph = await EvaluateAsync(baseSnapshot, oldCatalog, request, cancellationToken, inspectPreparedOutputs: false); Validate(oldCatalog, oldGraph); }
            else
            {
                oldGraph = [];
            }

            HashSet<string> changed = (await Git(_root, cancellationToken, "diff", "--name-only", "--no-renames", "-z", @base, head)).Split('\0', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
            if (request.IncludeWorkingTree)
            {
                changed.UnionWith((await Git(_root, cancellationToken, "diff", "--name-only", "--no-renames", "-z", head)).Split('\0', StringSplitOptions.RemoveEmptyEntries));
                changed.UnionWith((await Git(_root, cancellationToken, "ls-files", "--others", "--exclude-standard", "-z")).Split('\0', StringSplitOptions.RemoveEmptyEntries));
            }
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
            var selected = affected.Where(graph.ContainsKey).ToHashSet(StringComparer.Ordinal);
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
            bool requiresReplanning = selected.Any(id => graph[id].NeedsPreparation);
            var preparationKeys = selected.SelectMany(id => graph[id].PreparationKeys).ToHashSet(StringComparer.Ordinal);
            ImmutableArray<PlannedAction>.Builder actions = ImmutableArray.CreateBuilder<PlannedAction>(); var keys = new Dictionary<string, string>(StringComparer.Ordinal); var visiting = new HashSet<string>();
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

                Node node = graph[id]; ImmutableArray<InputFile> inputs = Fingerprint.Capture(evaluationRoot, node.Inputs);
                key = Fingerprint.Hash("planner-v1\n" + Fingerprint.Capture(_root, [typeof(BuildPlanner).Assembly.Location])[0].ContentHash + "\n" + toolchain + "\n" + node.Id + "\n" + Fingerprint.Compute(inputs) + "\n" + string.Join("\n", node.Dependencies.Order(StringComparer.Ordinal).Select(Key)) + "\n" + string.Join("\n", node.NativeCompilationKeys.Order(StringComparer.Ordinal)) + "\n" + unknownFingerprint);
                visiting.Remove(id); return keys[id] = key;
            }
            foreach (string nodeId in graph.Keys)
            {
                Key(nodeId); // Validate every cycle, including currently unaffected components.
            }

            var nativeIds = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (NativeBuildDefinition? native in selected.SelectMany(id => graph[id].Native))
            {
                string key = NativeBuildWorker.GetInputKey(native); if (nativeIds.ContainsKey(key))
                {
                    continue;
                }

                string actionId = "native:" + key; nativeIds.Add(key, actionId);
                string payload = JsonSerializer.Serialize(NativeBuildWorker.Rebase(native, _root));
                actions.Add(new(actionId, ActionKind.Build, Path.GetRelativePath(evaluationRoot, native.ProjectPath).Replace('\\', '/'), native.Configuration + "|" + native.RuntimeIdentifier, key, [], ["Required native producer"]) { Worker = native.Kind, Payload = payload, Affected = preparationKeys.Contains(key) || unknown || !oldDefinitions || NativeBuildWorker.CollectInputFiles(native).Any(f => changed.Contains(Path.GetRelativePath(evaluationRoot, f).Replace('\\', '/'))), OutputDirectories = [Path.GetRelativePath(evaluationRoot, NativeBuildWorker.GetOutputDirectory(native)).Replace('\\', '/').TrimEnd('/')] });
            }
            IEnumerable<string> managedSelection = requiresReplanning ? [] : selected;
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

                string? consumerPayload = node.Native.Count == 0 ? null : JsonSerializer.Serialize(node.Native.Select(n => NativeBuildWorker.Rebase(n, _root)).ToArray());
                actions.Add(new(buildId, ActionKind.Build, node.Project, node.Variant, Key(id), node.Dependencies.Order(StringComparer.Ordinal).Select(d => "build:" + d).Concat(node.Native.Select(n => nativeIds[NativeBuildWorker.GetInputKey(n)])).Distinct().ToImmutableArray(), [affected.Contains(id) ? "Changed input or downstream consumer" : "Required upstream dependency"])
                { Affected = compileAffected.Contains(id), Properties = props, OutputDirectories = node.Outputs, Payload = consumerPayload });
                if (node.IsTest && affected.Contains(id))
                {
                    string publishId = "publish:" + id;
                    actions.Add(new(publishId, ActionKind.Publish, node.Project, node.Variant, Fingerprint.Hash(Key(id) + "\npublish"), [buildId], ["Prepare selected test deployment without compilation"]) { Payload = consumerPayload, Category = node.Category, Properties = props.SetItem("NoBuild", "true").SetItem("NoRestore", "true"), OutputDirectories = node.Outputs.Select(p => p + "/publish").Take(1).ToImmutableArray() });
                    actions.Add(new("verify:" + id, ActionKind.Verify, node.Project, node.Variant, Fingerprint.Hash(Key(id) + "\nverify"), [publishId], ["Affected test must execute"]) { Payload = consumerPayload, Category = node.Category, Properties = props });
                }
            }
            // Capture every tracked and untracked non-generated file, not only known graph inputs:
            // unknown/new inputs must invalidate execution as well as evaluated project inputs.
            string inventory = request.IncludeWorkingTree
                ? await Git(_root, cancellationToken, "ls-files", "--cached", "--others", "--exclude-standard", "-z")
                : await Git(_root, cancellationToken, "ls-tree", "-r", "--name-only", "-z", head);
            IEnumerable<string> paths = inventory.Split('\0', StringSplitOptions.RemoveEmptyEntries).Where(p => !ModuleCatalog.Excluded(p)).Concat(graph.Values.SelectMany(n => n.Inputs));
            ImmutableArray<InputFile> captured = Fingerprint.Capture(evaluationRoot, paths.Where(p => !p.StartsWith("../", StringComparison.Ordinal) && !Path.IsPathRooted(p)));
            return new(1, @base, head, Fingerprint.Compute(captured), actions.ToImmutable()) { RepositoryRoot = _root, Configuration = request.Configuration, Runtime = request.Runtime, MissingArtifacts = request.MissingArtifacts, Inputs = captured, ToolchainFingerprint = toolchain, RequiresReplanning = requiresReplanning };
        }
        finally
        {
            if (baseSnapshot is not null)
            {
                Directory.Delete(baseSnapshot, true);
            }

            if (headSnapshot is not null)
            {
                Directory.Delete(headSnapshot, true);
            }
        }
    }
    private static bool IsDocumentation(string path) => path.EndsWith(".md", StringComparison.OrdinalIgnoreCase) || path.StartsWith("docs/", StringComparison.Ordinal);
    private static IReadOnlyDictionary<string, IReadOnlyCollection<string>> References(Dictionary<string, Node> graph) => graph.Values.GroupBy(n => n.AbsoluteProject).ToDictionary(g => g.Key, g => (IReadOnlyCollection<string>)g.SelectMany(n => n.AbsoluteReferences).Distinct(StringComparer.Ordinal).ToArray(), StringComparer.Ordinal);
    private static void Validate(ModuleCatalog catalog, Dictionary<string, Node> graph) => BoundaryValidator.Validate(catalog, References(graph));
    private async Task<Dictionary<string, Node>> EvaluateAsync(string evaluationRoot, ModuleCatalog catalog, PlanningRequest request, CancellationToken token, bool boundariesOnly = false, List<string>? diagnostics = null, bool inspectPreparedOutputs = true)
    {
        var graph = new Dictionary<string, Node>(StringComparer.Ordinal);
        var pending = new Queue<(string Path, ImmutableDictionary<string, string> Properties)>();
        var evaluated = new HashSet<string>(StringComparer.Ordinal);
        ImmutableDictionary<string, string> defaults = ImmutableDictionary<string, string>.Empty.WithComparers(StringComparer.OrdinalIgnoreCase).Add("Configuration", request.Configuration);
        if (request.Runtime is not null)
        {
            defaults = defaults.Add("RuntimeIdentifier", request.Runtime);
        }

        ImmutableDictionary<string, string> IsolateBuildOutputs(string path, ImmutableDictionary<string, string> properties)
        {
            if (request.IsolateVariantOutputs)
            {
                // Generated paths must never become part of a child's variant identity.
                properties = properties.Remove("BaseOutputPath").Remove("BaseIntermediateOutputPath");
                string identity = Relative(path) + "\n" + PropertyKey(properties.Remove("TargetFramework"));
                string directory = Path.Combine(evaluationRoot, "artifacts", "build", "variants", Fingerprint.Hash(identity));
                string relative = Path.GetRelativePath(Path.GetDirectoryName(path)!, directory).Replace('\\', '/');
                return properties.SetItem("BaseOutputPath", relative + "/bin/")
                    .SetItem("BaseIntermediateOutputPath", relative + "/obj/");
            }
            return catalog.Projects[path].ModuleId == "build"
                ? properties.SetItem("BaseOutputPath", "bin/planned/").SetItem("BaseIntermediateOutputPath", "obj/planned/") : properties;
        }
        foreach (ModuleProject? project in catalog.Projects.Values.OrderBy(p => p.Path, StringComparer.Ordinal))
        {
            pending.Enqueue((project.Path, IsolateBuildOutputs(project.Path, defaults)));
        }

        var referenceVariants = new Dictionary<string, List<(string Path, ImmutableDictionary<string, string> Properties)>>();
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
                JsonElement outer = await EvaluateProjectAsync(evaluationRoot, project.Path, properties, token);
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
                    JsonElement data;
                    try { data = await EvaluateProjectAsync(evaluationRoot, project.Path, effective, token); }
                    catch (Exception error) when (diagnostics is not null && error is not OperationCanceledException) { diagnostics.Add($"Evaluation failed: {project.Path} [{PropertyKey(effective)}]: {error.Message}"); continue; }
                    string projectPath = Relative(project.Path); string variant = PropertyKey(effective);
                    var referenceProperties = new List<(string Path, ImmutableDictionary<string, string> Properties)>();
                    var inputs = new HashSet<string>(StringComparer.Ordinal) { projectPath };
                    var noneInputs = new HashSet<string>(StringComparer.Ordinal);
                    var opaqueNativeInputs = new List<string>();
                    var imports = new HashSet<string>(StringComparer.Ordinal);
                    var explicitInputs = new HashSet<string>(StringComparer.Ordinal) { projectPath };
                    string managedOutput = Prop(data, "TargetDir") is { Length: > 0 } targetDirectory
                        && Prop(data, "TargetFileName") is { Length: > 0 } targetFile
                        ? Relative(Path.GetFullPath(Path.Combine(targetDirectory, targetFile), Path.GetDirectoryName(project.Path)!)) : "";
                    var refs = new List<string>();
                    foreach (string itemType in _inputItems)
                    {
                        foreach (JsonElement item in Items(data, itemType))
                        {
                            string? path = item.TryGetProperty("FullPath", out JsonElement full) ? full.GetString() : null;
                            path ??= Path.GetFullPath(item.GetProperty("Identity").GetString()!, Path.GetDirectoryName(project.Path)!);
                            string itemRelative = Relative(path);
                            if (itemType is "None" or "Content" && itemRelative.StartsWith("artifacts/", StringComparison.Ordinal)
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
                                referenceProperties.Add((path, inherited)); pending.Enqueue((path, inherited));
                                refs.Add(path);
                            }
                            else if (!ModuleCatalog.Excluded(Relative(path)))
                            {
                                string relative = Relative(path); inputs.Add(relative);
                                (itemType == "None" ? noneInputs : explicitInputs).Add(relative);
                            }
                        }
                    }

                    foreach (string import in Prop(data, "MSBuildAllProjects").Split(';', StringSplitOptions.RemoveEmptyEntries)) { string relative = Relative(Path.GetFullPath(import, Path.GetDirectoryName(project.Path)!)); inputs.Add(relative); explicitInputs.Add(relative); imports.Add(relative); }
                    // Preprocessing enumerates all actual imports, including SDK imports absent from MSBuildAllProjects.
                    string pp = Path.GetTempFileName();
                    try
                    {
                        if (!boundariesOnly)
                        {
                            await RunAsync(dotnetPath, evaluationRoot, token, new[] { "msbuild", project.Path, "-nologo", "-preprocess:" + pp }.Concat(effective.Select(p => "-p:" + p.Key + "=" + EscapeProperty(p.Value))).ToArray());
                            string[] lines = File.ReadAllLines(pp);
                            foreach (string line in lines) { string path = line.Trim(); if (Path.IsPathFullyQualified(path) && File.Exists(path)) { inputs.Add(Relative(path)); explicitInputs.Add(Relative(path)); imports.Add(Relative(path)); } }
                        }
                    }
                    finally { File.Delete(pp); }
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
                    IReadOnlyList<NativeBuildDefinition> natives = boundariesOnly ? [] : NativeDeclarationReader.Read(evaluationRoot, project.Path, Prop(data, "Configuration"), Prop(data, "RuntimeIdentifier") is { Length: > 0 } nativeRuntime ? nativeRuntime : null, nativeItems, hasLinkConsumer: Prop(data, "PublishAot").Equals("true", StringComparison.OrdinalIgnoreCase));
                    // SDK None globs describe content ownership, not compilation. Runtime-only
                    // native sources affect deployment and validation, not managed compilation.
                    // Explicit compiler/generator/resource/additional inputs always win.
                    var runtimeOnlyInputs = natives.Where(n => n.Outputs.Count > 0 && n.Outputs.All(o => o.Usage.All(u => u is "Runtime" or "Pack" or "Publish"))).SelectMany(NativeBuildWorker.CollectInputFiles).Select(Relative).ToHashSet(StringComparer.Ordinal);
                    var compilationNativeInputs = natives.Where(n => n.Outputs.Any(o => o.Usage.Any(u => u is "Compile" or "Link"))).SelectMany(NativeBuildWorker.CollectInputFiles).Select(Relative).ToHashSet(StringComparer.Ordinal);
                    inputs.ExceptWith(runtimeOnlyInputs.Where(p => noneInputs.Contains(p) && !explicitInputs.Contains(p) && !compilationNativeInputs.Contains(p)));
                    var outputs = new[] { Prop(data, "TargetDir"), Prop(data, "IntermediateOutputPath") }.Where(p => p.Length > 0).Select(p => Relative(Path.GetFullPath(p, Path.GetDirectoryName(project.Path)!)).TrimEnd('/')).Distinct().ToImmutableArray();
                    var node = new Node(projectPath + "|" + variant, projectPath, project.Path, variant, tfm, inputs, refs, [], outputs, Prop(data, "IsTestProject").Equals("true", StringComparison.OrdinalIgnoreCase), Prop(data, "LumyteTestCategory") is { Length: > 0 } category ? category : "Cpu");
                    if (natives.Count == 0)
                    {
                        node.UnsupportedReasons.AddRange(opaqueNativeInputs.Select(path => "Opaque native asset has no declared producer: " + path));
                    }
                    node.UnsupportedReasons.AddRange(imports.Where(path => _legacyNativeTargets.Contains(path, StringComparer.OrdinalIgnoreCase)).Select(path => "Legacy native import requires a declared toolchain adapter: " + path));
                    if (Items(data, "SlangShader").Any())
                    {
                        node.UnsupportedReasons.Add("SlangShader requires a declared shader toolchain adapter");
                    }
                    node.EvaluationItems = data.GetProperty("Items").GetRawText(); node.Properties = effective; node.WorkerProperties = effective.SetItem("Configuration", Prop(data, "Configuration")).SetItem("RuntimeIdentifier", Prop(data, "RuntimeIdentifier")); node.Native.AddRange(natives);
                    foreach (NativeBuildDefinition native in natives.Where(definition => definition.Outputs.Any(output => output.Usage.Contains("Compile") || output.Usage.Contains("Link"))))
                    {
                        string nativeKey = NativeBuildWorker.GetInputKey(native);
                        node.NativeCompilationKeys.Add(nativeKey);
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
            foreach ((string Path, ImmutableDictionary<string, string> Properties) reference in referenceVariants[node.Id])
            {
                Node[] candidates = graph.Values.Where(n => n.AbsoluteProject == reference.Path && PropertyKey(n.Properties.Remove("TargetFramework")) == PropertyKey(reference.Properties.Remove("TargetFramework")) && (!reference.Properties.TryGetValue("TargetFramework", out string? explicitTfm) || n.Tfm == explicitTfm)).ToArray();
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
                foreach (string dependency in node.Dependencies)
                {
                    dependencies.Add(await CanonicalizeAsync(dependency));
                }

                node.Dependencies.Clear(); node.Dependencies.AddRange(dependencies.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
                string[] collisions = node.Outputs.Where(outputs.ContainsKey).Select(p => outputs[p]).Distinct(StringComparer.Ordinal).ToArray();
                if (collisions.Length > 0)
                {
                    Node owner = graph[collisions[0]];
                    bool equivalent = collisions.Length == 1 && owner.AbsoluteProject == node.AbsoluteProject && owner.Tfm == node.Tfm
                        && owner.Outputs.SequenceEqual(node.Outputs) && owner.Inputs.SetEquals(node.Inputs)
                        && owner.Dependencies.SequenceEqual(node.Dependencies) && owner.IsTest == node.IsTest && owner.Category == node.Category
                        && owner.EvaluationItems == node.EvaluationItems && JsonSerializer.Serialize(owner.Native) == JsonSerializer.Serialize(node.Native);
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
                                .Concat(candidate.Properties.Select(p => "-p:" + p.Key + "=" + EscapeProperty(p.Value))).ToArray();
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
    /// <summary>Performs evaluate project asynchronously, observing cancellation.</summary>
    /// <param name="evaluationRoot">The evaluation root used by this operation.</param>
    /// <param name="project">The project used by this operation.</param>
    /// <param name="properties">The properties used by this operation.</param>
    /// <param name="token">The cancellation request for this operation.</param>
    public async Task<JsonElement> EvaluateProjectAsync(string evaluationRoot, string project, IReadOnlyDictionary<string, string> properties, CancellationToken token = default)
    {
        var args = new List<string> { "msbuild", project, "-nologo", "-getProperty:Configuration,RuntimeIdentifier,PublishAot,TargetFramework,TargetFrameworks,MSBuildAllProjects,TargetDir,TargetFileName,IntermediateOutputPath,IsTestProject,LumyteTestCategory", "-getItem:" + string.Join(',', _inputItems.Concat(new[] { "LumyteCargoBuild", "LumyteCMakeBuild", "LumyteNativeInput", "LumyteNativeOutput", "LumyteNativeEnvironment" })) };
        args.AddRange(properties.Select(p => "-p:" + p.Key + "=" + EscapeProperty(p.Value)));
        string result = await RunAsync(dotnetPath, evaluationRoot, token, args.ToArray());
        using var document = JsonDocument.Parse(result); return document.RootElement.Clone();
    }
    private static readonly string[] _legacyNativeTargets = ["build/Targets/ParleyNative.targets", "build/Targets/ParleyBrowser.targets", "build/Targets/Direct3D12Native.targets", "build/Targets/WgpuNative.targets", "build/Targets/UsvgNative.targets", "build/Targets/CefSupervisor.targets"];
    private static readonly string[] _nativeItems = ["LumyteCargoBuild", "LumyteCMakeBuild", "LumyteNativeInput", "LumyteNativeOutput", "LumyteNativeEnvironment"];
    private static readonly HashSet<string> _builtinMetadata = new(["Identity", "FullPath", "RootDir", "Filename", "Extension", "RelativeDir", "Directory", "RecursiveDir", "ModifiedTime", "CreatedTime", "AccessedTime", "DefiningProjectFullPath", "DefiningProjectDirectory", "DefiningProjectName", "DefiningProjectExtension"], StringComparer.Ordinal);
    private static readonly string[] _inputItems = ["ProjectReference", "Compile", "AdditionalFiles", "Analyzer", "EmbeddedResource", "Content", "None", "Reference", "LumyteBuildInput", "SlangShader"];
    private static string Prop(JsonElement data, string name) => data.GetProperty("Properties").TryGetProperty(name, out JsonElement value) ? value.GetString() ?? "" : "";
    private static IEnumerable<JsonElement> Items(JsonElement data, string name) => data.GetProperty("Items").TryGetProperty(name, out JsonElement items) ? items.EnumerateArray() : [];
    private sealed record Node(string Id, string Project, string AbsoluteProject, string Variant, string Tfm, HashSet<string> Inputs, List<string> AbsoluteReferences, List<string> Dependencies, ImmutableArray<string> Outputs, bool IsTest, string Category)
    {
        public List<string> UnsupportedReasons { get; } = [];
        public bool NeedsPreparation => PreparationKeys.Count > 0;
        public HashSet<string> PreparationKeys { get; } = new(StringComparer.Ordinal);
        public HashSet<string> NativeCompilationKeys { get; } = new(StringComparer.Ordinal);
        public string EvaluationItems { get; set; } = "";
        public ImmutableDictionary<string, string> WorkerProperties { get; set; } = ImmutableDictionary<string, string>.Empty;
        public ImmutableDictionary<string, string> Properties { get; set; } = ImmutableDictionary<string, string>.Empty;
        public List<NativeBuildDefinition> Native { get; } = [];
    }
    private Task<string> Git(string directory, CancellationToken token, params string[] args) => RunAsync("git", directory, token, args);
    private async Task<string> SnapshotAsync(string commit, CancellationToken token)
    {
        string dir = Path.Combine(Path.GetTempPath(), "lumyte-plan-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
        try { string archive = Path.Combine(dir, "snapshot.tar"); await Git(_root, token, "archive", "--format=tar", "--output=" + archive, commit); await RunAsync("tar", dir, token, "-xf", archive); File.Delete(archive); return dir; }
        catch { Directory.Delete(dir, true); throw; }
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
