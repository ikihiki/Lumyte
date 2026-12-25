using System.Xml.Linq;

namespace Lumyte.Build.Native;

/// <summary>Writes SDK-free MSBuild projects exposing validated native output items.</summary>
public static class NativeOutputProjectWriter
{
    // SDK-free: querying resolved outputs must never restore or run a native producer.
    /// <summary>Performs write for the build operation.</summary>
    /// <param name="file">The file used by this operation.</param>
    /// <param name="results">The results used by this operation.</param>
    /// <param name="rid">The rid used by this operation.</param>
    public static void Write(string file, IEnumerable<NativeBuildResult> results, string rid)
    {
        if (string.IsNullOrWhiteSpace(rid) || rid.IndexOfAny(['/', '\\']) >= 0 || rid is "." or "..")
        {
            throw new InvalidOperationException("A valid output RID is required.");
        }

        var items = new XElement("ItemGroup");
        var destinations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (NativeResolvedOutput? output in results.SelectMany(r => r.Outputs).Where(o => o.Present))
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
                items.Add(new XElement("LumyteResolvedNativeOutput", new XAttribute("Include", Escape(output.Path)),
                    new XElement("Usage", usage), new XElement("Destination", Escape(destination)),
                    new XElement("PackagePath", Escape($"runtimes/{rid}/native/{destination}"))));
            }
        }
        var document = new XDocument(new XElement("Project", items,
            new XElement("Target", new XAttribute("Name", "GetNativeOutputs"),
                new XAttribute("Returns", "@(LumyteResolvedNativeOutput)"))));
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

    static string Escape(string value)
    {
        foreach (char c in new[] { '%', '$', '@', '(', ')', ';', '?', '*' })
        {
            value = value.Replace(c.ToString(), "%" + ((int)c).ToString("X2"), StringComparison.Ordinal);
        }

        return value;
    }
}
