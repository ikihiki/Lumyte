using System.Xml.Linq;
using Fallout.Common;

namespace Lumyte.Build;

internal sealed partial class Build
{
    private Target Distribution => definition => definition.DependsOn(Samples, Pack);

    private Target Samples => definition => definition.DependsOn(Compile).Executes(RunSamplesAsync);

    private Target Pack => definition => definition.DependsOn(Compile).Executes(PackAsync);

    private Target PackPrebuilt => definition => definition.Executes(async () =>
    {
        await PackAsync(requirePrebuilt: true).ConfigureAwait(false);
    });

    private Target PublishWindowSample => definition => definition.DependsOn(Compile).Executes(PublishWindowSampleAsync);

    private Target DiagnosticGallery => definition => definition.Executes(GenerateDiagnosticGalleryAsync);

    [Fallout.Common.Parameter("Build only the CI native producer roots and their dependencies.")]
    public bool CiNativeBuild { get; set; }

    // Derive the host solution from the canonical list so new shared projects
    // automatically participate without maintaining multiple project inventories.
    [Fallout.Common.Parameter("Number of disjoint host workspace shards; defaults to one complete workspace.")]
    public int WorkspaceShardCount { get; set; } = 1;

    [Fallout.Common.Parameter("Zero-based host workspace shard index.")]
    public int WorkspaceShardIndex { get; set; }

    private string BuildSolution
    {
        get
        {
            if (!HostOnly)
            {
                if (WorkspaceShardCount != 1 || WorkspaceShardIndex != 0) { throw new ArgumentException("Workspace sharding requires --host-only."); }
                return Solution;
            }

            string source = Path.GetFullPath(Solution, RootDirectory);
            var document = XDocument.Load(source);
            foreach (XElement project in document.Descendants("Project").Where(element => element.Attribute("Path") is not null).ToArray())
            {
                string path = Path.GetFullPath(project.Attribute("Path")!.Value, Path.GetDirectoryName(source)!);
                bool testProject = path.Replace('\\', '/').Contains("/tests/", StringComparison.Ordinal);
                bool included = (!CiNativeBuild || !testProject)
                    && IsHostProject(path) && (!CiNativeBuild || IsCiNativeRoot(path));
                if (!included)
                {
                    project.Remove();
                    continue;
                }

                project.SetAttributeValue("Path", path);
            }

            (int Total, int Selected) partition = HostWorkspacePartition.Apply(document, WorkspaceShardIndex, WorkspaceShardCount);
            string platform = OperatingSystem.IsWindows() ? "Windows" : "Linux";
            string name = WorkspaceShardCount == 1 ? platform + ".slnx" : platform + ".quality-" + WorkspaceShardIndex + "-of-" + WorkspaceShardCount + ".slnx";
            string destination = Path.Combine(ArtifactRoot, "ci", name);
            Console.WriteLine($"Host workspace shard {WorkspaceShardIndex + 1}/{WorkspaceShardCount}: {partition.Selected}/{partition.Total} explicit projects.");
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            string content = document.ToString();
            if (!File.Exists(destination) || File.ReadAllText(destination) != content)
            {
                File.WriteAllText(destination, content);
            }

            return destination;
        }
    }

    private static bool IsCiNativeRoot(string path)
    {
        string name = Path.GetFileNameWithoutExtension(path);
        bool linuxX64 = OperatingSystem.IsLinux()
            && System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.X64;
        string normalized = path.Replace('\\', '/');
        if (normalized.Contains("/benchmarks/", StringComparison.Ordinal))
        {
            return false;
        }

        if (linuxX64)
        {
            return normalized.Contains("/src/", StringComparison.Ordinal);
        }

        return name == "Lumyte.Diagnostics.Server"
            || name == "Lumyte.Graphics.Text.Parley"
            || name == "Lumyte.Documentation.Runner"
            || (OperatingSystem.IsWindows() && name is "Lumyte.Graphics.Direct3D12" or "Lumyte.Platform.Windows.TextInput");
    }

    private static bool IsHostProject(string path)
    {
        string name = Path.GetFileNameWithoutExtension(path);
        return name switch
        {
            "Lumyte.Platform.Linux" => OperatingSystem.IsLinux(),
            "Lumyte.Platform.Windows" or "Lumyte.Platform.Windows.TextInput"
                or "Lumyte.Graphics.Direct3D12" => OperatingSystem.IsWindows(),
            _ => true,
        };
    }
}
