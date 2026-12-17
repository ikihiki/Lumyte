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
            foreach (XElement project in document.Descendants("Project").Where(element => element.Attribute("Path") is not null).ToArray())
            {
                string path = Path.GetFullPath(project.Attribute("Path")!.Value, Path.GetDirectoryName(source)!);
                if (!IsHostProject(path) || (CiNativeBuild && !IsCiNativeRoot(path)))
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

    private static bool IsCiNativeRoot(string path)
    {
        string name = Path.GetFileNameWithoutExtension(path);
        if (name.EndsWith(".Tests.Gpu", StringComparison.Ordinal))
        {
            if (System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture != System.Runtime.InteropServices.Architecture.X64)
            {
                return false;
            }

            if (OperatingSystem.IsWindows())
            {
                return name is "Lumyte.Graphics.Tests.Gpu" or "Lumyte.Graphics.Direct3D12.Tests.Gpu";
            }

            return OperatingSystem.IsLinux() && name is "Lumyte.Graphics.Tests.Gpu"
                or "Lumyte.Graphics.Hosting.Tests.Gpu" or "Lumyte.Graphics.Drawing.Tests.Gpu"
                or "Lumyte.Maps.Session.Tests.Gpu" or "Lumyte.Graphics.Svg.Tests.Gpu"
                or "Lumyte.Graphics.Wgpu.Tests.Gpu" or "Lumyte.UI.Application.Tests.Gpu";
        }

        bool linuxX64 = OperatingSystem.IsLinux()
            && System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.X64;
        string normalized = path.Replace('\\', '/');
        if (normalized.Contains("/benchmarks/", StringComparison.Ordinal))
        {
            return false;
        }

        if (normalized.Contains("/tests/", StringComparison.Ordinal))
        {
            return name == "Lumyte.Resources.Audio.IntegrationTests"
                || name.EndsWith(".Tests.Integration", StringComparison.Ordinal)
                || (linuxX64 && name.EndsWith(".Tests", StringComparison.Ordinal));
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
                or "Lumyte.Graphics.Direct3D12"
                or "Lumyte.Graphics.Direct3D12.Tests" or "Lumyte.Platform.Windows.TextInput.Tests" => OperatingSystem.IsWindows(),
            _ => true,
        };
    }
}
