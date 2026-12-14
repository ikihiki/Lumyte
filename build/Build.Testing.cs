using System.Xml.Linq;
using Fallout.Common;

namespace Lumyte.Build;

internal sealed partial class Build
{
    [Parameter("Maximum concurrent CPU test methods per assembly (1-64).")]
    public int TestConcurrency { get; set; } = 4;

    private Target Test => definition => definition.DependsOn(TestCpu);

    private Target TestCpu => definition => definition.DependsOn(Compile).Executes(() => RunTestLaneAsync("Cpu"));

    private Target TestIntegration => definition => definition.DependsOn(Compile).Executes(() => RunTestLaneAsync("Integration"));

    private Target TestGpu => definition => definition.DependsOn(Compile).Executes(() => RunTestLaneAsync("Gpu"));

    private Target TestGpuValidation => definition => definition.DependsOn(TestGpu).Executes(PipelineValidationAsync);

    private Target TestBrowserContracts => definition => definition.Executes(TestBrowserContractsAsync);

    private Target TestNative => definition => definition.Executes(TestCefSupervisorAsync);

    private Target TestRust => definition => definition.Executes(TestRustAsync);

    private Target TestWindowing => definition => definition.DependsOn(Compile).Executes(TestWindowingAsync);

    private Target TestDiagnosticsProcesses => definition => definition.DependsOn(Compile).Executes(TestDiagnosticsProcessesAsync);

    private Target TestDiagnosticsUi => definition => definition.DependsOn(Compile).Executes(TestDiagnosticsUiAsync);

    private Target TestSignals => definition => definition.DependsOn(Compile).Executes(TestSignalsAsync);

    private Target TestText => definition => definition.DependsOn(Compile).Executes(TestTextAsync);

    private Target TestAot => definition => definition.Executes(() => TestPublishedAotAsync());

    private Target TestAotGroup1 => definition => definition.Executes(() => TestPublishedAotAsync("balanced-1"));

    private Target TestAotGroup2 => definition => definition.Executes(() => TestPublishedAotAsync("balanced-2"));

    private async Task RunTestLaneAsync(string lane)
    {
        if (TestConcurrency is < 1 or > 64)
        {
            throw new ArgumentOutOfRangeException(nameof(TestConcurrency));
        }

        string canonical = Path.GetFullPath(Solution, RepositoryDirectory);
        string[] projects = XDocument.Load(canonical).Descendants("Project")
            .Where(element => element.Attribute("Path") is not null)
            .Select(element => Path.GetFullPath(element.Attribute("Path")!.Value, Path.GetDirectoryName(canonical)!))
            .Where(path => IsTestProjectName(Path.GetFileNameWithoutExtension(path)))
            .Where(IsHostProject)
            .Where(path => lane != "Cpu" || (!Path.GetFileNameWithoutExtension(path).EndsWith(".IntegrationTests", StringComparison.Ordinal)
                && !Path.GetFileNameWithoutExtension(path).EndsWith(".Integration.Tests", StringComparison.Ordinal)
                && !Path.GetFileNameWithoutExtension(path).EndsWith(".GpuTests", StringComparison.Ordinal)
                && !Path.GetFileNameWithoutExtension(path).EndsWith(".Gpu.Tests", StringComparison.Ordinal)))
            .Where(path => File.Exists(path) && XDocument.Load(path).Descendants("IsTestProject").Any(element => element.Value == "true"))
            .Order(StringComparer.Ordinal).ToArray();
        if (Project is not null)
        {
            string selected = Path.GetFullPath(Project, RepositoryDirectory).TrimEnd(Path.DirectorySeparatorChar);
            projects = projects.Where(path => path == selected || Path.GetDirectoryName(path) == selected).ToArray();
        }

        if (projects.Length == 0)
        {
            throw new InvalidOperationException("No host test projects match the requested project.");
        }

        string directory = Path.Combine(ArtifactRoot, "test-lanes");
        Directory.CreateDirectory(directory);
        string solution = Path.Combine(directory, lane + ".slnx");
        new XDocument(new XElement("Solution", projects.Select(path => new XElement("Project", new XAttribute("Path", path))))).Save(solution);
        string targets = Path.Combine(directory, lane + ".targets");
        string filter = lane == "Gpu" ? "Execution=Gpu"
            : lane == "Integration" ? "Execution!=Gpu&Execution=Integration" : "Execution!=Gpu&Execution!=Integration";
        var properties = new XElement("Project",
            new XElement("PropertyGroup",
                new XElement("VSTestTestCaseFilter", filter),
                new XElement("VSTestLogger", "trx%3bLogFileName=$(MSBuildProjectName).trx")));
        foreach (string path in projects)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            bool integration = name.EndsWith(".IntegrationTests", StringComparison.Ordinal) || name.EndsWith(".Integration.Tests", StringComparison.Ordinal);
            bool gpu = name.EndsWith(".GpuTests", StringComparison.Ordinal) || name.EndsWith(".Gpu.Tests", StringComparison.Ordinal);
            if ((lane == "Integration" && integration) || (lane == "Gpu" && gpu))
            {
                string escaped = path.Replace("%", "%25", StringComparison.Ordinal).Replace("'", "%27", StringComparison.Ordinal)
                    .Replace("$", "%24", StringComparison.Ordinal).Replace("@", "%40", StringComparison.Ordinal);
                properties.Add(new XElement("PropertyGroup", new XAttribute("Condition", $"'$(MSBuildProjectFullPath)' == '{escaped}'"),
                    new XElement("VSTestTestCaseFilter", lane == "Gpu" ? "Execution!=Integration" : "Execution!=Gpu")));
            }
        }

        new XDocument(properties).Save(targets);
        var environment = new Dictionary<string, string?>
        {
            ["LUMYTE_TEST_SERIAL"] = lane == "Gpu" ? "1" : null,
            ["LUMYTE_CPU_METHOD_PARALLELISM"] = lane == "Cpu" ? TestConcurrency.ToString(System.Globalization.CultureInfo.InvariantCulture) : null,
        };
        if (lane == "Cpu")
        {
            foreach (string key in Environment.GetEnvironmentVariables().Keys.Cast<string>()
                .Where(key => key.StartsWith("LUMYTE_", StringComparison.Ordinal) && (key.Contains("TEST", StringComparison.Ordinal) || key.Contains("BENCHMARK", StringComparison.Ordinal) || key.Contains("GPU", StringComparison.Ordinal))))
            {
                environment[key] = null;
            }
        }

        var arguments = new List<string>
        {
            "test", solution, "--configuration", Configuration, "--no-build", "--no-restore", "-m:1",
            "-p:LumyteTestLaneTargets=" + targets, "--results-directory", Path.Combine(ArtifactRoot, "test-results", lane.ToLowerInvariant()),
        };
        if (lane == "Gpu")
        {
            arguments.Add("--blame");
        }

        await DotNetWithEnvironmentAsync(environment, arguments.ToArray()).ConfigureAwait(false);
    }

    private static bool IsTestProjectName(string name)
        => name.EndsWith(".Tests", StringComparison.Ordinal) || name.EndsWith(".IntegrationTests", StringComparison.Ordinal)
            || name.EndsWith(".GpuTests", StringComparison.Ordinal);
}
