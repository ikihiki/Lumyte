using System.Text.Json;
using System.Xml.Linq;
using Lumyte.Build.Artifacts;

namespace Lumyte.Build.Native;

/// <summary>Writes SDK-free MSBuild projects exposing validated native output items.</summary>
public static class NativeOutputProjectWriter
{
    // SDK-free: querying resolved outputs must never restore or run a native producer.
    /// <summary>Performs write for the build operation.</summary>
    /// <param name="file">The file used by this operation.</param>
    /// <param name="results">The results used by this operation.</param>
    /// <param name="rid">The rid used by this operation.</param>
    /// <param name="definitions">Optional declarations carrying explicit output and tool property bindings.</param>
    public static void Write(string file, IEnumerable<NativeBuildResult> results, string rid, IReadOnlyList<NativeBuildDefinition>? definitions = null)
    {
        XDocument document = CreateDocument(file, results, rid, definitions);
        string path = Path.GetFullPath(file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { document.Save(temporary); File.Move(temporary, path, true); }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }
    }

    internal static XDocument CreateDocument(string file, IEnumerable<NativeBuildResult> results, string rid, IReadOnlyList<NativeBuildDefinition>? definitions = null)
    {
        if (string.IsNullOrWhiteSpace(rid) || rid.IndexOfAny(['/', '\\']) >= 0 || rid is "." or "..")
        {
            throw new InvalidOperationException("A valid output RID is required.");
        }

        NativeBuildResult[] resolved = results.ToArray();
        if (definitions is not null && definitions.Count != resolved.Length) { throw new InvalidOperationException("Native definitions and results differ."); }
        var items = new XElement("ItemGroup");
        var destinations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (NativeResolvedOutput? output in resolved.SelectMany(r => r.Outputs).Where(o => o.Present))
        {
            if (output.Path is null || !Path.IsPathFullyQualified(output.Path) || !File.Exists(output.Path))
            {
                throw new InvalidOperationException("Resolved native output is missing.");
            }

            string destination = output.Destination ?? Path.GetFileName(output.Path);
            if (Path.IsPathRooted(destination) || destination.Split('/', '\\').Any(p => p is ".." or "." || p.Length == 0))
            {
                throw new InvalidOperationException("Native destination escapes its placement root.");
            }

            foreach (string usage in output.Usage)
            {
                if (!new[] { "Compile", "Link", "Resource", "Runtime", "Pack", "Publish" }.Contains(usage))
                {
                    throw new InvalidOperationException("Unknown native output usage.");
                }

                string collision = usage + ":" + destination;
                if (destinations.TryGetValue(collision, out string? prior))
                {
                    if (prior != output.Path)
                    {
                        throw new InvalidOperationException("Native destination collision: " + destination);
                    }

                    continue;
                }
                destinations.Add(collision, output.Path);
                string source = output.Path;
                if (usage == "Link" && destination != Path.GetFileName(source))
                {
                    string projectionRoot = Path.GetFullPath(file) + ".inputs";
                    string target = ArtifactPaths.Resolve(projectionRoot, destination);
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    bool changed = !File.Exists(target) || ArtifactPaths.Hash(source) != ArtifactPaths.Hash(target)
                        || (!OperatingSystem.IsWindows() && File.GetUnixFileMode(source) != File.GetUnixFileMode(target));
                    if (changed)
                    {
                        string temporaryInput = target + ".tmp-" + Guid.NewGuid().ToString("N");
                        try
                        {
                            File.Copy(source, temporaryInput);
                            if (!OperatingSystem.IsWindows()) { File.SetUnixFileMode(temporaryInput, File.GetUnixFileMode(source)); }
                            File.Move(temporaryInput, target, true);
                        }
                        finally { if (File.Exists(temporaryInput)) { File.Delete(temporaryInput); } }
                    }
                    source = target;
                }
                items.Add(new XElement("LumyteResolvedNativeOutput", new XAttribute("Include", Escape(source)),
                    new XElement("Usage", usage), new XElement("Destination", Escape(destination)),
                    new XElement("PackagePath", Escape($"runtimes/{rid}/native/{destination}"))));
            }
        }
        var properties = new XElement("ItemGroup");
        var bound = new Dictionary<string, string>(StringComparer.Ordinal);
        if (definitions is not null)
        {
            for (int index = 0; index < definitions.Count; index++)
            {
                NativeBuildDefinition definition = definitions[index];
                foreach (string map in new[] { "NativeProperties", "ConstantProperties" })
                {
                    if (!definition.Options.TryGetValue(map, out string? json)) { continue; }
                    foreach ((string name, string declared) in JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? throw new InvalidOperationException("Invalid native property map."))
                    {
                        if (!name.StartsWith("Lumyte", StringComparison.Ordinal) || name.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '_') || name is "LumytePlanExecution" or "LumytePlannedProject" or "LumyteNativeSkip")
                        { throw new InvalidOperationException("Reserved or invalid native property: " + name); }
                        string value = map == "ConstantProperties" ? declared : declared == "."
                            ? NativeBuildWorker.GetArtifactDirectory(definition)
                            : resolved[index].Artifacts.TryGetValue(declared, out string? artifact) ? artifact : throw new InvalidOperationException("Missing native property artifact: " + declared);
                        if (bound.TryGetValue(name, out string? prior) && prior != value) { throw new InvalidOperationException("Conflicting native property: " + name); }
                        bound[name] = value;
                    }
                }
            }
            foreach ((string name, string value) in bound)
            { properties.Add(new XElement("LumyteResolvedNativeProperty", new XAttribute("Include", name), new XElement("Value", Escape(value)))); }
        }
        var document = new XDocument(new XElement("Project", items, properties,
            new XElement("Target", new XAttribute("Name", "GetNativeOutputs"), new XAttribute("Returns", "@(LumyteResolvedNativeOutput)")),
            new XElement("Target", new XAttribute("Name", "GetNativeProperties"), new XAttribute("Returns", "@(LumyteResolvedNativeProperty)"))));
        return document;
    }

    static string Escape(string value)
    {
        foreach (char c in new[] { '%', '$', '@', '(', ')', ';', '?', '*' })
        {
            value = value.Replace(c.ToString(), "%" + ((int)c).ToString("X2"), StringComparison.Ordinal);
        }

        return value;
    }
}
