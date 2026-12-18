using System.Text.Json;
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
        await RestoreAsync().ConfigureAwait(false);
        await PackAsync().ConfigureAwait(false);
    });

    private Target PublishWindowSample => definition => definition.DependsOn(Compile).Executes(PublishWindowSampleAsync);

    private Target DiagnosticGallery => definition => definition.Executes(GenerateDiagnosticGalleryAsync);

    [Fallout.Common.Parameter("Build only the CI native producer roots and their dependencies.")]
    public bool CiNativeBuild { get; set; }

    // Derive the host solution from the canonical list so new shared projects
    // automatically participate without maintaining multiple project inventories.
    private string BuildSolution
    {
        get
        {
            if (!HostOnly)
            {
                return Solution;
            }

            string source = Path.GetFullPath(Solution, RootDirectory);
            var document = XDocument.Load(source);
            HashSet<string>? testRoots = CiNativeBuild ? CollectCiTestRoots() : null;
            foreach (XElement project in document.Descendants("Project").Where(element => element.Attribute("Path") is not null).ToArray())
            {
                string path = Path.GetFullPath(project.Attribute("Path")!.Value, Path.GetDirectoryName(source)!);
                bool testProject = path.Replace('\\', '/').Contains("/tests/", StringComparison.Ordinal);
                bool included = testProject && testRoots is not null
                    ? testRoots.Contains(path)
                    : (testRoots?.Contains(path) ?? false) || (IsHostProject(path) && (!CiNativeBuild || IsCiNativeRoot(path)));
                if (!included)
                {
                    project.Remove();
                    continue;
                }

                project.SetAttributeValue("Path", path);
            }

            string destination = Path.Combine(ArtifactRoot, "ci", OperatingSystem.IsWindows() ? "Windows.slnx" : "Linux.slnx");
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            string content = document.ToString();
            if (!File.Exists(destination) || File.ReadAllText(destination) != content)
            {
                File.WriteAllText(destination, content);
            }

            return destination;
        }
    }

    // Build roots come from the same category targets used by Restore and Publish.
    // This traversal evaluates project lists only; it never builds or restores.
    private HashSet<string> CollectCiTestRoots()
    {
        var roots = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        bool x64 = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.X64;
        string[] categories = OperatingSystem.IsLinux() && x64 ? ["Cpu", "Integration", "Gpu"]
            : x64 ? ["Integration", "Gpu"] : ["Integration"];
        foreach (string category in categories)
        {
            var arguments = new List<string>
            {
                "msbuild", "tests/Categories/Test" + category + ".proj", "-nologo",
                "-target:CollectProjects", "-getTargetResult:CollectProjects",
            };
            if (category == "Gpu")
            {
                arguments.Add("-p:GpuBackend=" + (OperatingSystem.IsWindows() ? "Direct3D12" : "Linux"));
            }

            string output = ProcessRunner.RunAsync(DotNetExecutable, arguments, RootDirectory, captureOutput: true).GetAwaiter().GetResult();
            using var result = JsonDocument.Parse(output);
            foreach (JsonElement item in result.RootElement.GetProperty("TargetResults").GetProperty("CollectProjects").GetProperty("Items").EnumerateArray())
            {
                roots.Add(Path.GetFullPath(item.GetProperty("Identity").GetString()!, RootDirectory));
            }
        }

        return roots;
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
