using System.Collections;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Lumyte.Build.Artifacts;
using Lumyte.Build.Planning;

namespace Lumyte.Build.Execution;

internal static class PlannedReferences
{
    private static string ProjectionPath(string root, string relative)
    {
        string path = ArtifactPaths.Resolve(root, relative);
        for (string? current = path; current is not null && current != Path.GetPathRoot(current); current = Path.GetDirectoryName(current))
        {
            if (new FileInfo(current).LinkTarget is not null) { throw new InvalidDataException("Symbolic link rejected: " + current); }
        }
        return path;
    }
    private static string? NativeProps(string root, BuildPlan plan, PlannedAction action)
    {
        if (action.Payload is not null) { _ = ProjectionPath(root, "artifacts/build/native-consumers/" + Fingerprint.Hash(action.Id + action.InputKey) + ".props"); }
        return NativeConsumer.WriteProps(root, plan, action);
    }

    private sealed class ValidationEpoch { internal int Value; internal int Validated; }
    private static readonly ConditionalWeakTable<BuildPlan, ValidationEpoch> _epochs = new();
    internal static void Invalidate(BuildPlan plan)
    {
        ValidationEpoch state = _epochs.GetOrCreateValue(plan);
        Volatile.Write(ref state.Validated, 0); Interlocked.Increment(ref state.Value);
    }
    internal static void MarkValidated(BuildPlan plan) => Volatile.Write(ref _epochs.GetOrCreateValue(plan).Validated, 1);

    internal sealed class Context
    {
        private readonly SemaphoreSlim _generation = new(1, 1);
        private readonly Dictionary<string, string?> _prepared = new(StringComparer.Ordinal);
        private readonly Dictionary<string, EvaluatedProjectReferences> _references = new(StringComparer.Ordinal);
        private readonly Dictionary<string, JsonElement> _evaluations = new(StringComparer.Ordinal);
        private readonly Dictionary<string, (string Owner, byte[] Bytes)> _files = new(StringComparer.Ordinal);
        private BuildPlan? _plan;
        private string? _scope;
        private int _epoch;
        internal int TotalEvaluationCount { get; private set; }
        private void Clear()
        {
            _prepared.Clear(); _references.Clear(); _evaluations.Clear(); _files.Clear(); _plan = null; _scope = null;
        }
        internal async Task<string?> WriteAsync(string root, string dotnet, BuildPlan plan, PlannedAction action, CancellationToken token)
        {
            await _generation.WaitAsync(token).ConfigureAwait(false);
            try
            {
                token.ThrowIfCancellationRequested();
                string environment = string.Join("\n", Environment.GetEnvironmentVariables().Cast<DictionaryEntry>()
                    .OrderBy(entry => (string)entry.Key, StringComparer.Ordinal).Select(entry => entry.Key + "=" + entry.Value));
                string executable = Path.IsPathFullyQualified(dotnet) ? dotnet : (Environment.GetEnvironmentVariable("PATH") ?? "")
                    .Split(Path.PathSeparator).Select(directory => Path.Combine(directory, dotnet + (OperatingSystem.IsWindows() && !dotnet.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? ".exe" : ""))).FirstOrDefault(File.Exists) ?? dotnet;
                string scope = Path.GetFullPath(root) + "\0" + dotnet + "\0" + (File.Exists(executable) ? ArtifactPaths.Hash(executable) : "missing")
                    + "\0" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(environment)));
                int epoch = Volatile.Read(ref _epochs.GetOrCreateValue(plan).Value);
                bool validated = Volatile.Read(ref _epochs.GetOrCreateValue(plan).Validated) != 0;
                if (!validated || !ReferenceEquals(_plan, plan) || _scope != scope || _epoch != epoch)
                { Clear(); _plan = plan; _scope = scope; _epoch = epoch; }
                if (!plan.Actions.Any(candidate => candidate.Id == action.Id && candidate == action))
                { throw new InvalidDataException("Reference projection action is not part of its immutable plan."); }
                var byId = plan.Actions.ToDictionary(candidate => candidate.Id, StringComparer.Ordinal);
                var needed = new HashSet<string>(StringComparer.Ordinal);
                void Include(string id)
                {
                    if (!needed.Add(id)) { return; }
                    foreach (string dependency in byId[id].PrerequisiteIds) { Include(dependency); }
                }
                Include(action.Id);
                // Native inventories are live inputs, not memoized metadata.
                foreach (PlannedAction cached in plan.Actions.Where(candidate => needed.Contains(candidate.Id) && candidate.Id != action.Id && _prepared.ContainsKey(candidate.Id) && candidate.Payload is not null))
                { _ = NativeProps(root, plan, cached); }
                foreach ((string path, (string Owner, byte[] Bytes) file) in _files.Where(pair => needed.Contains(pair.Value.Owner)))
                {
                    byte[] expected = file.Bytes;
                    string safe = ProjectionPath(root, Path.GetRelativePath(root, path).Replace('\\', '/'));
                    if (!File.Exists(safe) || !File.ReadAllBytes(safe).AsSpan().SequenceEqual(expected))
                    { Directory.CreateDirectory(Path.GetDirectoryName(safe)!); File.WriteAllBytes(safe, expected); }
                }
                string? nativeProps = NativeProps(root, plan, action);
                Dictionary<string, string?> prepared = _prepared;
                if (action.Kind != ActionKind.Build)
                {
                    // Phase-specific native projections must not replace a build's projection.
                    prepared = new Dictionary<string, string?>(_prepared, StringComparer.Ordinal);
                    foreach (PlannedAction owner in plan.Actions.Where(candidate => candidate.Kind == ActionKind.Build && candidate.Worker == "MSBuild"
                        && candidate.ProjectPath == action.ProjectPath && candidate.VariantKey == action.VariantKey)) { prepared.Remove(owner.Id); }
                }
                string? result = await WriteCoreAsync(root, dotnet, plan, action, nativeProps, token, prepared, new HashSet<string>(StringComparer.Ordinal),
                    _references, _evaluations, (path, owner, bytes) => _files[path] = (owner, bytes), () => TotalEvaluationCount++).ConfigureAwait(false);
                if (Volatile.Read(ref _epochs.GetOrCreateValue(plan).Value) != epoch)
                { throw new InvalidDataException("Plan validation failed during reference projection generation."); }
                if (!validated) { Clear(); }
                return result;
            }
            catch { Clear(); PlannedReferences.Invalidate(plan); throw; }
            finally { _generation.Release(); }
        }
    }

    private sealed record EvaluatedReference(string ActionId, bool IsAssemblyReference);
    private sealed record EvaluatedProjectReferences(List<EvaluatedReference> Edges);

    // Worker properties include evaluated SDK defaults; only original global
    // properties propagate to references. Recover them by exact canonical identity,
    // never by parsing the unescaped VariantKey or guessing a child variant.
    private static Dictionary<string, string> ReferenceGlobals(BuildPlan plan, PlannedAction build)
    {
        foreach (string? configuration in new[] { MSBuildWorker.Configuration(plan, build), plan.Configuration, null }.Distinct())
        {
            foreach (string? runtime in new[] { MSBuildWorker.Runtime(plan, build), plan.Runtime, null, "" }.Distinct())
            {
                var globals = build.Properties.ToDictionary(property => property.Key, property => property.Value, StringComparer.OrdinalIgnoreCase);
                if (configuration is null) { globals.Remove("Configuration"); } else { globals["Configuration"] = configuration; }
                if (runtime is null) { globals.Remove("RuntimeIdentifier"); } else { globals["RuntimeIdentifier"] = runtime; }
                string identity = string.Join(";", globals.OrderBy(property => property.Key, StringComparer.OrdinalIgnoreCase).Select(property => property.Key + "=" + property.Value));
                if (identity == build.VariantKey) { return globals; }
            }
        }
        throw new InvalidDataException("Cannot reconstruct evaluated reference globals for planned owner: " + build.ProjectPath);
    }

    private static string CompatibleTransitiveMetadata(BuildPlan plan, PlannedAction selected)
    {
        Dictionary<string, string> globals = ReferenceGlobals(plan, selected);
        string Matches(string metadata, string pattern) => "$([System.Text.RegularExpressions.Regex]::IsMatch('%(ProjectReference." + metadata + ")', '" + MSBuildWorker.EscapeProperty(pattern) + "'))";
        string Assignments(string metadata, IEnumerable<KeyValuePair<string, string>> properties)
        {
            string pairs = string.Join("|", properties.Where(property => !property.Value.Contains('\''))
                .Select(property => "(?i:" + Regex.Escape(property.Key) + ")=" + Regex.Escape(property.Value)));
            return Matches(metadata, pairs.Length == 0 ? @"^(?:\s*;)*\s*$" : @"^(?:\s*;|\s*(?:" + pairs + @")\s*(?:;|$))*$");
        }
        // Removing an absent global (for example the SDK's WebPublishProfileFile)
        // changes nothing. Removing any selected global changes its planned identity.
        string names = string.Join("|", globals.Keys.Select(Regex.Escape));
        return string.Join(" and ", new[]
        {
            Matches("GlobalPropertiesToRemove", @"^(?:\s*(?:[A-Za-z_][A-Za-z0-9_.]*)?\s*;)*\s*(?:[A-Za-z_][A-Za-z0-9_.]*)?\s*$"),
            "!(" + Matches("GlobalPropertiesToRemove", @"(?i)(^|;)\s*(?:" + names + @")\s*(;|$)") + ")",
            Assignments("AdditionalProperties", globals),
            Assignments("SetConfiguration", globals.Where(property => property.Key.Equals("Configuration", StringComparison.OrdinalIgnoreCase))),
            Assignments("SetPlatform", globals.Where(property => property.Key.Equals("Platform", StringComparison.OrdinalIgnoreCase))),
            Assignments("SetTargetFramework", globals.Where(property => property.Key.Equals("TargetFramework", StringComparison.OrdinalIgnoreCase)))
        });
    }

    private static async Task<string?> WriteCoreAsync(string root, string dotnet, BuildPlan plan, PlannedAction action, string? nativeProps, CancellationToken token,
        Dictionary<string, string?> prepared, HashSet<string> active, Dictionary<string, EvaluatedProjectReferences> references,
        Dictionary<string, JsonElement> evaluations, Action<string, string, byte[]> capture, Action evaluated)
    {
        if (!action.Properties.ContainsKey("BaseOutputPath"))
        {
            return nativeProps;
        }
        // Phase-only properties and prerequisites do not describe reference identity.
        PlannedAction build;
        if (action.Kind == ActionKind.Build)
        {
            // Ordinary SDK plans may share a variant label across distinct consumers.
            // A build action owns itself; only later phases need an owning-build lookup.
            build = action;
        }
        else
        {
            PlannedAction[] candidates = plan.Actions.Where(candidate => candidate.Kind == ActionKind.Build
                && candidate.Worker == "MSBuild" && candidate.ProjectPath == action.ProjectPath && candidate.VariantKey == action.VariantKey).ToArray();
            if (candidates.Length > 0 && candidates.All(candidate => !candidate.OutputDirectories.Any(path => path.StartsWith("artifacts/build/variants/", StringComparison.Ordinal))))
            { return nativeProps; }
            build = candidates.SingleOrDefault()
                ?? throw new InvalidDataException("Missing unique owning build for planned references: " + action.Id);
        }
        // Publish writes a distribution directory, but still consumes its owning build's isolated references.
        if (!build.OutputDirectories.Any(p => p.StartsWith("artifacts/build/variants/", StringComparison.Ordinal))) { return nativeProps; }
        if (prepared.TryGetValue(build.Id, out string? existing)) { return existing; }
        if (!active.Add(build.Id)) { throw new InvalidDataException("Cyclic prepared reference: " + build.Id); }
        var directReferences = new List<EvaluatedReference>();
        var arguments = new List<string> { "msbuild", Path.Combine(root, build.ProjectPath), "-nologo", "-getItem:ProjectReference",
            MSBuildWorker.PropertyArgument("Configuration", MSBuildWorker.Configuration(plan, build)) };
        foreach (KeyValuePair<string, string> property in build.Properties)
        {
            arguments.Add(MSBuildWorker.PropertyArgument(property.Key, property.Value));
        }
        if (MSBuildWorker.Runtime(plan, build) is { } runtime)
        {
            arguments.Add(MSBuildWorker.PropertyArgument("RuntimeIdentifier", runtime));
        }
        if (!evaluations.TryGetValue(build.Id, out JsonElement evaluation))
        {
            using var document = JsonDocument.Parse(await ProcessRunner.RunAsync(dotnet, arguments, root, token));
            evaluation = document.RootElement.Clone(); evaluations.Add(build.Id, evaluation); evaluated();
        }
        references[build.Id] = new(directReferences);
        var updates = new XElement("ItemGroup");
        var preparedTools = new XElement("PropertyGroup");
        var deploying = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonElement reference in evaluation.GetProperty("Items").GetProperty("ProjectReference").EnumerateArray())
        {
            string Metadata(string name) => reference.TryGetProperty(name, out JsonElement value) ? value.GetString() ?? "" : "";
            string path = Path.GetRelativePath(root, Metadata("FullPath")).Replace('\\', '/');
            Dictionary<string, string> inherited = ReferenceGlobals(plan, build);
            inherited.Remove("TargetFramework");
            inherited.Remove("BaseOutputPath"); inherited.Remove("BaseIntermediateOutputPath");
            inherited.Remove("OutputPath"); inherited.Remove("IntermediateOutputPath");
            inherited.Remove("AppendTargetFrameworkToOutputPath"); inherited.Remove("AppendRuntimeIdentifierToOutputPath");
            foreach (string name in Metadata("GlobalPropertiesToRemove").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                inherited.Remove(name);
            }
            foreach (string name in new[] { "SetConfiguration", "SetPlatform", "SetTargetFramework", "AdditionalProperties" })
            {
                foreach (string assignment in Metadata(name).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    int split = assignment.IndexOf('=');
                    if (split > 0) { inherited[assignment[..split]] = assignment[(split + 1)..]; }
                }
            }
            PlannedAction[] candidates = plan.Actions.Where(a => a.Kind == ActionKind.Build && a.Worker == "MSBuild" &&
                a.ProjectPath == path && build.PrerequisiteIds.Contains(a.Id)).Where(candidate =>
                {
                    Dictionary<string, string> globals = ReferenceGlobals(plan, candidate);
                    foreach (string name in new[] { "BaseOutputPath", "BaseIntermediateOutputPath", "OutputPath", "IntermediateOutputPath", "AppendTargetFrameworkToOutputPath", "AppendRuntimeIdentifierToOutputPath" }) { globals.Remove(name); }
                    if (!inherited.ContainsKey("TargetFramework")) { globals.Remove("TargetFramework"); }
                    return inherited.Count == globals.Count && inherited.All(property => globals.TryGetValue(property.Key, out string? value) && value == property.Value);
                }).ToArray();
            PlannedAction[] sameFramework = candidates.Where(candidate => candidate.Properties.GetValueOrDefault("TargetFramework") == build.Properties.GetValueOrDefault("TargetFramework")).ToArray();
            PlannedAction selected = sameFramework.Length == 1 ? sameFramework[0]
                : candidates.Length == 1 ? candidates[0]
                : throw new InvalidDataException((candidates.Length == 0 ? "Missing" : "Ambiguous") + " planned reference: " + path + " for owner " + build.ProjectPath);
            directReferences.Add(new(selected.Id, !Metadata("ReferenceOutputAssembly").Trim().Equals("false", StringComparison.OrdinalIgnoreCase)));
            if (!Metadata("ReferenceOutputAssembly").Trim().Equals("false", StringComparison.OrdinalIgnoreCase)
                && !Metadata("Private").Trim().Equals("false", StringComparison.OrdinalIgnoreCase)
                && !Metadata("OutputItemType").Trim().Equals("Analyzer", StringComparison.OrdinalIgnoreCase)) { deploying.Add(selected.Id); }
            string? toolProperty = Path.GetFileName(path) switch
            {
                "Lumyte.Documentation.Compiler.csproj" => "LumyteDocumentationCompilerAssembly",
                "Lumyte.ShaderCompiler.csproj" => "LumyteShaderToolPath",
                _ => null,
            };
            if (toolProperty is not null)
            {
                string filename = Path.GetFileNameWithoutExtension(path) + ".dll";
                string? assembly = selected.OutputDirectories.Select(directory => Path.Combine(root, directory, filename)).FirstOrDefault(File.Exists);
                if (assembly is null) { throw new FileNotFoundException("Prepared compiler prerequisite is missing: " + path); }
                preparedTools.Add(new XElement(toolProperty, MSBuildWorker.EscapeProperty(assembly)));
            }
            string properties = string.Join(";", selected.Properties.Select(p => p.Key + "=" + MSBuildWorker.EscapeProperty(p.Value)))
                + ";Configuration=" + MSBuildWorker.EscapeProperty(MSBuildWorker.Configuration(plan, selected))
                + ";RuntimeIdentifier=" + MSBuildWorker.EscapeProperty(MSBuildWorker.Runtime(plan, selected) ?? "");
            string? childProps = await WriteCoreAsync(root, dotnet, plan, selected, NativeProps(root, plan, selected), token, prepared, active, references, evaluations, capture, evaluated);
            if (childProps is not null) { properties += ";CustomBeforeMicrosoftCommonTargets=" + MSBuildWorker.EscapeProperty(childProps); }
            string original = Metadata("AdditionalProperties");
            if (original.Contains("'", StringComparison.Ordinal)) { throw new InvalidDataException("Unsupported quote in reference properties"); }
            // Each base path is relative to the referenced project, not to its consumer.
            updates.Add(new XElement("ProjectReference", new XAttribute("Update", Metadata("Identity")),
                new XElement("LumytePreparedOutputDirectory", new XAttribute("Condition", "'%(ProjectReference.AdditionalProperties)' == '" + original + "'"), MSBuildWorker.EscapeProperty(Path.GetFullPath(selected.OutputDirectories[0], root))),
                new XElement("AdditionalProperties", new XAttribute("Condition", "'%(ProjectReference.AdditionalProperties)' == '" + original + "'"), original + ";" + properties)));
        }
        if (build.HasEvaluatedDeploymentEdges && !deploying.SetEquals(build.DeploymentPrerequisiteIds))
        { throw new InvalidDataException("ProjectReference deployment metadata changed; replan required: " + build.ProjectPath); }
        string generated = ProjectionPath(root, "artifacts/build/planned-references/" + Fingerprint.Hash(action.Id) + ".targets");
        Directory.CreateDirectory(Path.GetDirectoryName(generated)!);
        var project = new XElement("Project");
        if (nativeProps is not null) { project.Add(new XElement("Import", new XAttribute("Project", nativeProps))); }
        project.Add(preparedTools); project.Add(updates);
        // NuGet adds transitive ProjectReference items during target execution, after
        // evaluation-time updates. Route those items before SDK reference resolution.
        var actions = plan.Actions.ToDictionary(candidate => candidate.Id, StringComparer.Ordinal);
        var closure = new HashSet<string>(StringComparer.Ordinal);
        void Include(string id)
        {
            if (!closure.Add(id)) { return; }
            foreach (string dependency in actions[id].PrerequisiteIds) { Include(dependency); }
        }
        foreach (string id in build.PrerequisiteIds) { Include(id); }
        // Action prerequisites also include host tools, analyzers and native producers.
        // They remain build prerequisites, but cannot select an SDK compile reference.
        // Only follow this owner's evaluated assembly-reference edges, retaining the
        // exact child variants already resolved from each edge's MSBuild metadata.
        var assemblyClosure = new HashSet<string>(StringComparer.Ordinal);
        void IncludeAssemblyReferences(string owner)
        {
            if (!references.TryGetValue(owner, out EvaluatedProjectReferences? ownerReferences))
            { throw new InvalidDataException("Missing evaluated reference routing for owner: " + owner); }
            foreach (EvaluatedReference edge in ownerReferences.Edges.Where(reference => reference.IsAssemblyReference))
            {
                if (assemblyClosure.Add(edge.ActionId)) { IncludeAssemblyReferences(edge.ActionId); }
            }
        }
        IncludeAssemblyReferences(build.Id);
        var transitive = new XElement("Target", new XAttribute("Name", "ResolveLumytePlannedTransitiveReferences"),
            new XAttribute("AfterTargets", "IncludeTransitiveProjectReferences"),
            new XAttribute("Condition", "'$(MSBuildProjectFullPath)' == '" + MSBuildWorker.EscapeProperty(Path.GetFullPath(build.ProjectPath, root)) + "'"));
        foreach (IGrouping<string, PlannedAction> group in closure.Select(id => actions[id])
            .Where(candidate => candidate.Kind == ActionKind.Build && candidate.Worker == "MSBuild").GroupBy(candidate => candidate.ProjectPath))
        {
            string condition = "'%(ProjectReference.FullPath)' == '" + MSBuildWorker.EscapeProperty(Path.GetFullPath(group.Key, root))
                + "' and '%(ProjectReference.LumytePreparedOutputDirectory)' == ''";
            PlannedAction[] candidates = group.Where(candidate => assemblyClosure.Contains(candidate.Id)).ToArray();
            if (candidates.Length > 1)
            {
                // SDK-added references have no branch provenance: like ordinary
                // ProjectReference items they inherit the current owner's globals.
                // Match that evaluated identity, not the nearest/first branch variant.
                string[] outputProperties = ["BaseOutputPath", "BaseIntermediateOutputPath", "OutputPath", "IntermediateOutputPath", "AppendTargetFrameworkToOutputPath", "AppendRuntimeIdentifierToOutputPath", "TargetFramework"];
                Dictionary<string, string> inherited = ReferenceGlobals(plan, build);
                foreach (string name in outputProperties) { inherited.Remove(name); }
                PlannedAction[] inheritedCandidates = candidates.Where(candidate =>
                {
                    Dictionary<string, string> globals = ReferenceGlobals(plan, candidate);
                    foreach (string name in outputProperties) { globals.Remove(name); }
                    return inherited.Count == globals.Count && inherited.All(property => globals.TryGetValue(property.Key, out string? value) && value == property.Value)
                        && candidate.Properties.GetValueOrDefault("TargetFramework") == build.Properties.GetValueOrDefault("TargetFramework");
                }).ToArray();
                if (inheritedCandidates.Length == 1) { candidates = inheritedCandidates; }
            }
            if (candidates.Length != 1)
            {
                transitive.Add(new XElement("Error", new XAttribute("Condition", condition),
                    new XAttribute("Text", (candidates.Length == 0 ? "Missing planned assembly route for transitive reference: " : "Ambiguous planned transitive reference: ") + group.Key)));
                continue;
            }
            PlannedAction selected = candidates[0];
            string compatibleMetadata = CompatibleTransitiveMetadata(plan, selected);
            transitive.Add(new XElement("Error", new XAttribute("Condition", condition + " and !(" + compatibleMetadata + ")"),
                new XAttribute("Text", "Transitive reference overrides require an explicit evaluated route: " + group.Key)));
            condition += " and " + compatibleMetadata;
            string properties = string.Join(";", selected.Properties.Select(property => property.Key + "=" + MSBuildWorker.EscapeProperty(property.Value)))
                + ";Configuration=" + MSBuildWorker.EscapeProperty(MSBuildWorker.Configuration(plan, selected))
                + ";RuntimeIdentifier=" + MSBuildWorker.EscapeProperty(MSBuildWorker.Runtime(plan, selected) ?? "");
            if (prepared.TryGetValue(selected.Id, out string? childProps) && childProps is not null)
            { properties += ";CustomBeforeMicrosoftCommonTargets=" + MSBuildWorker.EscapeProperty(childProps); }
            transitive.Add(new XElement("ItemGroup", new XElement("ProjectReference", new XAttribute("Update", "@(ProjectReference)"),
                new XAttribute("Condition", condition),
                new XElement("LumytePreparedOutputDirectory", MSBuildWorker.EscapeProperty(Path.GetFullPath(selected.OutputDirectories[0], root))),
                new XElement("AdditionalProperties", properties))));
        }
        project.Add(transitive);
        using var buffer = new MemoryStream();
        new XDocument(project).Save(buffer);
        byte[] bytes = buffer.ToArray();
        File.WriteAllBytes(generated, bytes);
        capture(generated, action.Id, bytes);
        prepared[build.Id] = generated;
        active.Remove(build.Id);
        return generated;
    }
}
