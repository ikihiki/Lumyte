using System.Text.Json;
using System.Xml.Linq;
using Lumyte.Build.Planning;

namespace Lumyte.Build.Execution;

internal static class PlannedReferences
{
    public static async Task<string?> WriteAsync(string root, string dotnet, BuildPlan plan, PlannedAction action, string? nativeProps, CancellationToken token)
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
        foreach (JsonElement reference in document.RootElement.GetProperty("Items").GetProperty("ProjectReference").EnumerateArray())
        {
            string Metadata(string name) => reference.TryGetProperty(name, out JsonElement value) ? value.GetString() ?? "" : "";
            string path = Path.GetRelativePath(root, Metadata("FullPath")).Replace('\\', '/');
            var inherited = build.Properties.ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase);
            inherited["Configuration"] = MSBuildWorker.Configuration(plan, build);
            inherited["RuntimeIdentifier"] = MSBuildWorker.Runtime(plan, build) ?? "";
            inherited.Remove("TargetFramework");
            inherited.Remove("BaseOutputPath"); inherited.Remove("BaseIntermediateOutputPath");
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
            string properties = string.Join(";", selected.Properties.Select(p => p.Key + "=" + MSBuildWorker.EscapeProperty(p.Value)))
                + ";Configuration=" + MSBuildWorker.EscapeProperty(MSBuildWorker.Configuration(plan, selected))
                + ";RuntimeIdentifier=" + MSBuildWorker.EscapeProperty(MSBuildWorker.Runtime(plan, selected) ?? "");
            string original = Metadata("AdditionalProperties");
            if (original.Contains("'", StringComparison.Ordinal)) { throw new InvalidDataException("Unsupported quote in reference properties"); }
            // Each base path is relative to the referenced project, not to its consumer.
            updates.Add(new XElement("ProjectReference", new XAttribute("Update", Metadata("Identity")),
                new XElement("AdditionalProperties", new XAttribute("Condition", "'%(ProjectReference.AdditionalProperties)' == '" + original + "'"), original + ";" + properties)));
        }
        string generated = Path.Combine(root, "artifacts", "build", "planned-references", Fingerprint.Hash(action.Id) + ".targets");
        Directory.CreateDirectory(Path.GetDirectoryName(generated)!);
        var project = new XElement("Project");
        if (nativeProps is not null) { project.Add(new XElement("Import", new XAttribute("Project", nativeProps))); }
        project.Add(updates);
        new XDocument(project).Save(generated);
        return generated;
    }
}
