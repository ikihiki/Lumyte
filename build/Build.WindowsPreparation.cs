using System.Collections.Immutable;
using System.Text.Json;
using Lumyte.Build.Modules;
using Lumyte.Build.Planning;

namespace Lumyte.Build;

/// <summary>Restricts package preparation to explicitly authorized current Windows builds.</summary>
internal static class WindowsProjectPreparationPolicy
{
    /// <summary>Returns whether package metadata may be provisioned before current-tree planning.</summary>
    public static bool ShouldPrepare(bool windows, bool noRestore, bool noBuild) => windows && !noRestore && !noBuild;

    /// <summary>Rejects historical snapshot requests before canonical package preparation.</summary>
    public static bool IsCurrentWorkingTree(bool includeWorkingTree, string headRef) => includeWorkingTree && headRef == "HEAD";

    /// <summary>Resolves a project without allowing a selected path or symlink to escape the canonical tree.</summary>
    public static string CanonicalProject(string root, string project)
    {
        root = Path.GetFullPath(root);
        string path = Path.GetFullPath(project, root);
        string relative = Path.GetRelativePath(root, path);
        if (Escapes(relative)) { throw new ArgumentException("Windows package preparation requires a canonical repository project.", nameof(project)); }
        string physicalRoot = new DirectoryInfo(root).ResolveLinkTarget(true)?.FullName ?? root;
        string physical = physicalRoot;
        foreach (string segment in relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            physical = Path.Combine(physical, segment);
            FileSystemInfo info = Directory.Exists(physical) ? new DirectoryInfo(physical) : new FileInfo(physical);
            if (info.Exists && info.LinkTarget is not null) { physical = info.ResolveLinkTarget(true)!.FullName; }
            if (Escapes(Path.GetRelativePath(physicalRoot, physical)))
            { throw new ArgumentException("Windows package preparation cannot traverse a project link outside the canonical tree.", nameof(project)); }
        }
        static bool Escapes(string relativePath) => relativePath == ".." || relativePath.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) || Path.IsPathRooted(relativePath);
        return path;
    }
}

internal sealed partial class Build
{
    private async Task PrepareCurrentWindowsProjectsAsync(PlanningRequest request, bool noBuild, CancellationToken token)
    {
        if (!WindowsProjectPreparationPolicy.ShouldPrepare(OperatingSystem.IsWindows(), request.NoRestore, noBuild)) { return; }
        if (!WindowsProjectPreparationPolicy.IsCurrentWorkingTree(request.IncludeWorkingTree, request.HeadRef))
        { throw new ArgumentException("Windows package preparation is restricted to the canonical working tree at HEAD."); }
        var catalog = ModuleCatalog.Load(RepositoryDirectory);
        ImmutableDictionary<string, string> defaults = request.Properties.WithComparers(StringComparer.OrdinalIgnoreCase).SetItem("Configuration", request.Configuration);
        if (request.Runtime is not null) { defaults = defaults.SetItem("RuntimeIdentifier", request.Runtime); }
        var pending = new Queue<(string Project, ImmutableDictionary<string, string> Properties)>();
        foreach (string project in request.Roots) { pending.Enqueue((project, defaults)); }
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var adapter = new LegacyNativeAdapter(RepositoryDirectory, DotNetExecutable);
        while (pending.TryDequeue(out (string Project, ImmutableDictionary<string, string> Properties) item))
        {
            string project = WindowsProjectPreparationPolicy.CanonicalProject(RepositoryDirectory, item.Project);
            if (!catalog.Projects.ContainsKey(project)) { throw new InvalidDataException("Package preparation cannot restore an unowned project: " + project); }
            string identity = project + "\n" + string.Join(";", item.Properties.OrderBy(property => property.Key, StringComparer.OrdinalIgnoreCase).Select(property => property.Key + "=" + property.Value));
            if (!visited.Add(identity)) { continue; }
            if (visited.Count > catalog.Projects.Count * 64) { throw new InvalidDataException("Unbounded Windows preparation property variants."); }
            string[] properties = item.Properties.Select(property => "-p:" + property.Key + "=" + EscapeWindowsPreparationProperty(property.Value)).ToArray();
            string output = await Execution.ProcessRunner.RunAsync(DotNetExecutable,
                new[] { "msbuild", project, "-nologo", "-getProperty:TargetFramework,TargetFrameworks,MSBuildAllProjects", "-getItem:ProjectReference" }.Concat(properties), RepositoryDirectory, token).ConfigureAwait(false);
            using var document = JsonDocument.Parse(output);
            JsonElement data = document.RootElement;
            string frameworks = data.GetProperty("Properties").GetProperty("TargetFrameworks").GetString() ?? "";
            if (!item.Properties.ContainsKey("TargetFramework") && frameworks.Length > 0)
            {
                foreach (string framework in frameworks.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                { pending.Enqueue((project, item.Properties.SetItem("TargetFramework", framework))); }
                continue;
            }
            string preprocessed = Path.GetTempFileName();
            bool direct3d;
            try
            {
                await Execution.ProcessRunner.RunAsync(DotNetExecutable, new[] { "msbuild", project, "-nologo", "-preprocess:" + preprocessed }.Concat(properties), RepositoryDirectory, token).ConfigureAwait(false);
                string import = Path.GetFullPath(Path.Combine(RepositoryDirectory, "build/Targets/Direct3D12Native.targets"));
                direct3d = (await File.ReadAllLinesAsync(preprocessed, token).ConfigureAwait(false)).Select(line => line.Trim())
                    .Any(line => Path.IsPathFullyQualified(line) && File.Exists(line) && Path.GetFullPath(line).Equals(import, StringComparison.OrdinalIgnoreCase));
            }
            finally { File.Delete(preprocessed); }
            if (direct3d)
            {
                await adapter.PrepareAgilityAsync(project, item.Properties, noRestore: request.NoRestore, noBuild: noBuild, token).ConfigureAwait(false);
            }
            foreach (JsonElement reference in data.GetProperty("Items").GetProperty("ProjectReference").EnumerateArray())
            {
                string Metadata(string name) => reference.TryGetProperty(name, out JsonElement value) ? value.GetString() ?? "" : "";
                ImmutableDictionary<string, string> inherited = item.Properties;
                foreach (string name in Metadata("GlobalPropertiesToRemove").Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                { inherited = inherited.Remove(name); }
                foreach (string name in new[] { "SetConfiguration", "SetPlatform", "SetTargetFramework", "AdditionalProperties" })
                {
                    foreach (string assignment in Metadata(name).Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                    {
                        int split = assignment.IndexOf('=');
                        if (split <= 0) { throw new InvalidDataException("Invalid Windows preparation reference properties."); }
                        inherited = inherited.SetItem(assignment[..split], assignment[(split + 1)..]);
                    }
                }
                pending.Enqueue((Metadata("FullPath"), inherited));
            }
        }
    }

    private static string EscapeWindowsPreparationProperty(string value) => value.Replace("%", "%25", StringComparison.Ordinal)
        .Replace(";", "%3B", StringComparison.Ordinal).Replace(",", "%2C", StringComparison.Ordinal);
}
