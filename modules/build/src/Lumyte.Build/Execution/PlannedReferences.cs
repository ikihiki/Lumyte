using System.Text.Json;
using System.Xml.Linq;
using Lumyte.Build.Planning;

namespace Lumyte.Build.Execution;

internal static class PlannedReferences
{
    public static Task<string?> WriteAsync(string root, string dotnet, BuildPlan plan, PlannedAction action, string? nativeProps, CancellationToken token) =>
        WriteCoreAsync(root, dotnet, plan, action, nativeProps, token, new Dictionary<string, string?>(StringComparer.Ordinal), new HashSet<string>(StringComparer.Ordinal));

    private static async Task<string?> WriteCoreAsync(string root, string dotnet, BuildPlan plan, PlannedAction action, string? nativeProps, CancellationToken token,
        Dictionary<string, string?> prepared, HashSet<string> active)
    {
        if (!action.Properties.ContainsKey("BaseOutputPath") ||
            !action.OutputDirectories.Any(p => p.StartsWith("artifacts/build/variants/", StringComparison.Ordinal)))
        {
            return nativeProps;
        }
        // Phase-only properties and prerequisites do not describe reference identity.
        PlannedAction build = plan.Actions.SingleOrDefault(candidate => candidate.Kind == ActionKind.Build
            && candidate.Worker == "MSBuild" && candidate.ProjectPath == action.ProjectPath && candidate.VariantKey == action.VariantKey)
            ?? throw new InvalidDataException("Missing unique owning build for planned references: " + action.Id);
        if (prepared.TryGetValue(build.Id, out string? existing)) { return existing; }
        if (!active.Add(build.Id)) { throw new InvalidDataException("Cyclic prepared reference: " + build.Id); }
        var arguments = new List<string> { "msbuild", Path.Combine(root, build.ProjectPath), "-nologo", "-getItem:ProjectReference",
            "-p:Configuration=" + MSBuildWorker.EscapeProperty(MSBuildWorker.Configuration(plan, build)) };
        foreach (KeyValuePair<string, string> property in build.Properties)
        {
            arguments.Add("-p:" + property.Key + "=" + MSBuildWorker.EscapeProperty(property.Value));
        }
        if (MSBuildWorker.Runtime(plan, build) is { } runtime)
        {
            arguments.Add("-p:RuntimeIdentifier=" + MSBuildWorker.EscapeProperty(runtime));
        }
        using var document = JsonDocument.Parse(await ProcessRunner.RunAsync(dotnet, arguments, root, token));
        var updates = new XElement("ItemGroup");
        var preparedTools = new XElement("PropertyGroup");
        foreach (JsonElement reference in document.RootElement.GetProperty("Items").GetProperty("ProjectReference").EnumerateArray())
        {
            string Metadata(string name) => reference.TryGetProperty(name, out JsonElement value) ? value.GetString() ?? "" : "";
            string path = Path.GetRelativePath(root, Metadata("FullPath")).Replace('\\', '/');
            var inherited = build.Properties.ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase);
            inherited["Configuration"] = MSBuildWorker.Configuration(plan, build);
            inherited["RuntimeIdentifier"] = MSBuildWorker.Runtime(plan, build) ?? "";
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
                inherited.All(p => p.Key switch
                {
                    "Configuration" => MSBuildWorker.Configuration(plan, candidate) == p.Value,
                    "RuntimeIdentifier" => (MSBuildWorker.Runtime(plan, candidate) ?? "") == p.Value,
                    _ => candidate.Properties.GetValueOrDefault(p.Key) == p.Value
                })).ToArray();
            PlannedAction selected = candidates.SingleOrDefault(c => c.Properties.GetValueOrDefault("TargetFramework") == build.Properties.GetValueOrDefault("TargetFramework"))
                ?? (candidates.Length == 1 ? candidates[0] : null)
                ?? throw new InvalidDataException("Ambiguous planned reference: " + path);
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
            string? childProps = await WriteCoreAsync(root, dotnet, plan, selected, NativeConsumer.WriteProps(root, plan, selected), token, prepared, active);
            if (childProps is not null) { properties += ";CustomBeforeMicrosoftCommonTargets=" + MSBuildWorker.EscapeProperty(childProps); }
            string original = Metadata("AdditionalProperties");
            if (original.Contains("'", StringComparison.Ordinal)) { throw new InvalidDataException("Unsupported quote in reference properties"); }
            // Each base path is relative to the referenced project, not to its consumer.
            updates.Add(new XElement("ProjectReference", new XAttribute("Update", Metadata("Identity")),
                new XElement("LumytePreparedOutputDirectory", new XAttribute("Condition", "'%(ProjectReference.AdditionalProperties)' == '" + original + "'"), MSBuildWorker.EscapeProperty(Path.GetFullPath(selected.OutputDirectories[0], root))),
                new XElement("AdditionalProperties", new XAttribute("Condition", "'%(ProjectReference.AdditionalProperties)' == '" + original + "'"), original + ";" + properties)));
        }
        string generated = Path.Combine(root, "artifacts", "build", "planned-references", Fingerprint.Hash(action.Id) + ".targets");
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
        var transitive = new XElement("Target", new XAttribute("Name", "ResolveLumytePlannedTransitiveReferences"),
            new XAttribute("AfterTargets", "IncludeTransitiveProjectReferences"),
            new XAttribute("Condition", "'$(MSBuildProjectFullPath)' == '" + MSBuildWorker.EscapeProperty(Path.GetFullPath(build.ProjectPath, root)) + "'"));
        foreach (IGrouping<string, PlannedAction> group in closure.Select(id => actions[id])
            .Where(candidate => candidate.Kind == ActionKind.Build && candidate.Worker == "MSBuild").GroupBy(candidate => candidate.ProjectPath))
        {
            string condition = "'%(ProjectReference.FullPath)' == '" + MSBuildWorker.EscapeProperty(Path.GetFullPath(group.Key, root))
                + "' and '%(ProjectReference.LumytePreparedOutputDirectory)' == ''";
            PlannedAction[] candidates = group.ToArray();
            if (candidates.Length != 1)
            {
                transitive.Add(new XElement("Error", new XAttribute("Condition", condition),
                    new XAttribute("Text", "Ambiguous planned transitive reference: " + group.Key)));
                continue;
            }
            PlannedAction selected = candidates[0];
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
        new XDocument(project).Save(generated);
        prepared[build.Id] = generated;
        active.Remove(build.Id);
        return generated;
    }
}
