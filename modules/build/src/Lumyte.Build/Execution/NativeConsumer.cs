using System.Text.Json;
using System.Xml.Linq;
using Lumyte.Build.Artifacts;
using Lumyte.Build.Native;
using Lumyte.Build.Planning;

namespace Lumyte.Build.Execution;

internal static class NativeConsumer
{
    // This scope lasts for one projection/copy only. Do not retain producer keys across
    // calls: source, tool and environment changes must still be observed next time.
    private sealed class ResultReader(BuildPlan plan)
    {
        private readonly Dictionary<string, string> _keys = new(StringComparer.Ordinal);
        internal NativeBuildResult[] Read(PlannedAction action)
        {
            if (action.Payload is null) { return []; }
            NativeBuildDefinition[] definitions = JsonSerializer.Deserialize<NativeBuildDefinition[]>(action.Payload)
                ?? throw new InvalidDataException("Invalid native consumer payload");
            return definitions.Select(definition =>
            {
                NativeBuildDefinition consumer = NativeBuildWorker.Rebase(definition, plan.RepositoryRoot);
                string declaration = NativeBuildWorker.GetDeclarationKey(consumer);
                if (!_keys.TryGetValue(declaration, out string? key))
                {
                    key = NativeBuildWorker.GetInputKey(consumer);
                    _keys.Add(declaration, key);
                }
                // Keep each alias's output roles/destinations and read live inventories.
                return NativeBuildWorker.ReadCachedResult(consumer, key);
            }).ToArray();
        }
    }
    public static NativeBuildResult[] Results(BuildPlan plan, PlannedAction action) => new ResultReader(plan).Read(action);
    internal static NativeBuildResult[] CachedResults(BuildPlan plan, PlannedAction action)
    {
        if (action.Payload is null) { return []; }
        NativeBuildDefinition[] definitions = JsonSerializer.Deserialize<NativeBuildDefinition[]>(action.Payload)
            ?? throw new InvalidDataException("Invalid cached native consumer payload.");
        var actions = plan.Actions.ToDictionary(candidate => candidate.Id, StringComparer.Ordinal);
        return definitions.Select(definition =>
        {
            NativeBuildDefinition consumer = NativeBuildWorker.Rebase(definition, plan.RepositoryRoot);
            string declaration = NativeBuildWorker.GetDeclarationKey(consumer);
            PlannedAction[] matches = action.PrerequisiteIds.Select(id => actions.TryGetValue(id, out PlannedAction? prerequisite)
                    ? prerequisite : throw new InvalidDataException("Missing cached native prerequisite: " + id))
                .Where(candidate => candidate.Worker == definition.Kind && candidate.Kind is ActionKind.Build or ActionKind.Reuse)
                .Where(candidate => candidate.Payload is not null && NativeBuildWorker.GetDeclarationKey(NativeBuildWorker.Rebase(
                    JsonSerializer.Deserialize<NativeBuildDefinition>(candidate.Payload) ?? throw new InvalidDataException("Invalid cached native producer payload."), plan.RepositoryRoot)) == declaration).ToArray();
            if (matches.Length != 1) { throw new InvalidDataException("Missing or ambiguous cached native producer: " + definition.Id); }
            PlannedAction producer = matches[0];
            Artifacts.ArtifactPaths.ValidateHash(producer.InputKey);
            string expected = "artifacts/native/" + producer.InputKey + "/outputs";
            if (producer.OutputDirectories.Length != 1 || producer.OutputDirectories[0] != expected)
            { throw new InvalidDataException("Cached native output differs from its producer key."); }
            return NativeBuildWorker.ReadCachedResult(consumer, producer.InputKey);
        }).ToArray();
    }

    internal static PlannedAction[] DeploymentActions(BuildPlan plan, PlannedAction consumer)
    {
        var actions = plan.Actions.ToDictionary(action => action.Id, StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var results = new List<PlannedAction>();
        void Visit(PlannedAction action)
        {
            if (!seen.Add(action.Id)) { return; }
            if (action.Worker != "MSBuild") { throw new InvalidDataException("Invalid managed deployment consumer: " + action.Id); }
            results.Add(action);
            foreach (string id in action.DeploymentPrerequisiteIds)
            {
                if (!actions.TryGetValue(id, out PlannedAction? dependency)) { throw new InvalidDataException("Missing native deployment prerequisite: " + id); }
                if (dependency.Worker != "MSBuild" || dependency.Kind is not (ActionKind.Build or ActionKind.Reuse)) { throw new InvalidDataException("Invalid managed deployment prerequisite: " + id); }
                Visit(dependency);
            }
        }
        Visit(consumer);
        return results.ToArray();
    }
    private static NativeBuildResult[] DeploymentResults(BuildPlan plan, PlannedAction consumer, ResultReader reader)
        => DeploymentActions(plan, consumer).SelectMany(reader.Read).ToArray();

    public static string? WriteProps(string root, BuildPlan plan, PlannedAction action)
    {
        var reader = new ResultReader(plan);
        NativeBuildResult[] results = reader.Read(action);
        NativeBuildResult[] links = DeploymentResults(plan, action, reader)
            .Select(result => new NativeBuildResult(result.Outputs.Where(output => output.Usage.Contains("Link"))
                .Select(output => output with { Usage = new[] { "Link" } }).ToArray())).Where(result => result.Outputs.Count > 0).ToArray();
        if (results.Length == 0 && links.Length == 0)
        {
            return null;
        }

        string path = ArtifactPaths.Resolve(root, "artifacts/build/native-consumers/" + Fingerprint.Hash(action.Id + action.InputKey) + ".props");
        XDocument document = NativeOutputProjectWriter.CreateDocument(path, results.Select(r => new NativeBuildResult(r.Outputs.Select(o => o with { Usage = o.Usage.Where(u => u is "Compile" or "Link" or "Resource").ToArray() }).ToArray())).Concat(links), MSBuildWorker.Runtime(plan, action) is { Length: > 0 } runtime ? runtime : "any");
        var group = new XElement("ItemGroup");
        foreach (XElement output in document.Descendants("LumyteResolvedNativeOutput"))
        {
            string usage = output.Element("Usage")!.Value;
            string item = usage switch
            {
                "Compile" => "Compile",
                "Resource" => "EmbeddedResource",
                _ => MSBuildWorker.Runtime(plan, action) == "browser-wasm" ? "NativeFileReference" : "NativeLibrary",
            };
            var element = new XElement(item, new XAttribute("Include", output.Attribute("Include")!.Value));
            if (usage == "Resource")
            {
                element.Add(new XElement("LogicalName", output.Element("Destination")!.Value), new XElement("WithCulture", "false"));
            }
            group.Add(element);
        }

        var properties = new XElement("PropertyGroup");
        NativeBuildDefinition[] definitions = action.Payload is null ? [] : JsonSerializer.Deserialize<NativeBuildDefinition[]>(action.Payload) ?? [];
        for (int index = 0; index < definitions.Length; index++)
        {
            NativeBuildDefinition definition = definitions[index];
            NativeBuildResult result = results[index];
            foreach ((string property, string selector) in ReadMap(definition, "NativeProperties"))
            {
                string? artifact;
                if (selector == ".")
                {
                    NativeBuildDefinition rebased = NativeBuildWorker.Rebase(definition, root);
                    artifact = NativeBuildWorker.GetArtifactDirectory(rebased);
                    if (!Directory.Exists(artifact)) { throw new InvalidDataException("Prepared native bundle directory is missing"); }
                }
                else if (!result.Artifacts.TryGetValue(selector, out artifact)) { throw new InvalidDataException("Prepared native property artifact is missing: " + selector); }
                AddProperty(property, artifact);
            }
            foreach ((string property, string value) in ReadMap(definition, "ConstantProperties")) { AddProperty(property, value); }
            if (definition.Options.TryGetValue("OriginalOutputs", out string? original))
            {
                foreach (string relative in JsonSerializer.Deserialize<string[]>(original) ?? throw new InvalidDataException("Invalid original output inventory"))
                {
                    string file = ArtifactPaths.Resolve(root, relative);
                    foreach (string item in new[] { "None", "Content", "NativeFileReference" })
                    {
                        group.AddFirst(new XElement(item, new XAttribute("Remove", Escape(file))));
                    }
                }
            }
        }
        void AddProperty(string name, string value)
        {
            if (!name.StartsWith("Lumyte", StringComparison.Ordinal) || name.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_') || name is "LumytePlanExecution" or "LumytePlannedProject" or "LumyteNativeSkip")
            {
                throw new InvalidDataException("Reserved or invalid native consumer property: " + name);
            }
            XElement? existing = properties.Element(name);
            string escaped = Escape(value);
            if (existing is not null && existing.Value != escaped) { throw new InvalidDataException("Conflicting native consumer property: " + name); }
            if (existing is null) { properties.Add(new XElement(name, escaped)); }
        }
        document.Root!.AddFirst(properties); document.Root.Add(group);
        using var buffer = new MemoryStream();
        document.Save(buffer);
        byte[] bytes = buffer.ToArray();
        // Never expose the output-only document before its tool bindings are attached.
        // A concurrent SDK reader must see either complete version, not a missing-property window.
        if (!File.Exists(path) || !File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temporary = ArtifactPaths.Resolve(root, Path.GetRelativePath(root, path).Replace('\\', '/') + "." + Guid.NewGuid().ToString("N") + ".tmp");
            try { File.WriteAllBytes(temporary, bytes); File.Move(temporary, path, true); }
            finally { if (File.Exists(temporary)) { File.Delete(temporary); } }
        }
        return path;
    }
    private static Dictionary<string, string> ReadMap(NativeBuildDefinition definition, string name) => definition.Options.TryGetValue(name, out string? value)
        ? JsonSerializer.Deserialize<Dictionary<string, string>>(value) ?? throw new InvalidDataException("Invalid native consumer property map") : [];
    private static string Escape(string value)
    {
        foreach (char character in new[] { '%', '$', '@', '(', ')', ';', '?', '*' }) { value = value.Replace(character.ToString(), "%" + ((int)character).ToString("X2"), StringComparison.Ordinal); }
        return value;
    }
    public static async Task<string> DeploymentRootAsync(string root, string dotnet, BuildPlan plan, PlannedAction action, CancellationToken token)
    {
        if (action.Kind == ActionKind.Publish)
        {
            return ArtifactPaths.Resolve(root, action.OutputDirectories[0]);
        }

        var args = new List<string> { "msbuild", ArtifactPaths.Resolve(root, action.ProjectPath), "-getProperty:TargetDir", "-p:Configuration=" + MSBuildWorker.EscapeProperty(MSBuildWorker.Configuration(plan, action)), "-p:LumyteNativeSkip=true" };
        foreach (KeyValuePair<string, string> p in action.Properties.Where(p => p.Key is not "Configuration" and not "RuntimeIdentifier"))
        {
            args.Add("-p:" + p.Key + "=" + MSBuildWorker.EscapeProperty(p.Value));
        }

        if (MSBuildWorker.Runtime(plan, action) is { } runtime)
        {
            args.Add("-p:RuntimeIdentifier=" + MSBuildWorker.EscapeProperty(runtime));
        }

        string target = (await ProcessRunner.RunAsync(dotnet, args, root, token)).Trim();
        string relative = Path.GetRelativePath(root, Path.GetFullPath(target)).Replace('\\', '/').TrimEnd('/');
        string full = ArtifactPaths.Resolve(root, relative);
        if (!action.OutputDirectories.Any(d => relative == d || relative.StartsWith(d + "/", StringComparison.Ordinal)))
        {
            throw new InvalidDataException("TargetDir outside authorized outputs");
        }

        return full;
    }
    public static async Task PlaceAsync(string root, string dotnet, BuildPlan plan, PlannedAction action, bool remove, CancellationToken token, Func<PlannedAction, NativeBuildResult[]>? readResults = null)
    {
        if (action.Worker != "MSBuild" || action.Kind == ActionKind.Verify)
        {
            return;
        }

        NativeBuildResult[] results = readResults is null ? DeploymentResults(plan, action, new ResultReader(plan))
            : DeploymentActions(plan, action).SelectMany(readResults).ToArray();
        if (results.Length == 0)
        {
            return;
        }

        string target = await DeploymentRootAsync(root, dotnet, plan, action, token);
        string role = action.Kind == ActionKind.Publish ? "Publish" : "Runtime";
        var destinations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (NativeResolvedOutput? output in results.SelectMany(r => r.Outputs).Where(o => o.Present && (o.Usage.Contains(role) || (action.Kind == ActionKind.Publish && o.Usage.Contains("Runtime")))))
        {
            string source = ArtifactPaths.Resolve(root, Path.GetRelativePath(root, output.Path!).Replace('\\', '/'));
            string destination = ArtifactPaths.Resolve(target, output.Destination ?? Path.GetFileName(source));
            if (destinations.TryGetValue(destination, out string? prior) && prior != source)
            {
                throw new InvalidDataException("Deployment destination collision: " + destination);
            }

            if (File.Exists(destination) && destination != source
                && (!File.ReadAllBytes(destination).AsSpan().SequenceEqual(File.ReadAllBytes(source))
                    || !OperatingSystem.IsWindows() && File.GetUnixFileMode(destination) != File.GetUnixFileMode(source)))
            { throw new InvalidDataException("Deployment destination collision: " + destination); }
            destinations[destination] = source;
        }
        foreach ((string? destination, string? source) in destinations)
        {
            token.ThrowIfCancellationRequested();
            if (remove) { if (File.Exists(destination)) { File.Delete(destination); } continue; }
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            string temporary = destination + ".native-" + Guid.NewGuid().ToString("N");
            try
            {
                File.Copy(source, temporary);
                if (!OperatingSystem.IsWindows()) { File.SetUnixFileMode(temporary, File.GetUnixFileMode(source)); }
                File.Move(temporary, destination, true);
            }
            finally
            {
                if (File.Exists(temporary))
                {
                    File.Delete(temporary);
                }
            }
        }
    }
}
