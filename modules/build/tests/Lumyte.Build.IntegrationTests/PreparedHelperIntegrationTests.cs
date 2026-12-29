using System.Collections.Immutable;
using System.Xml.Linq;
using Lumyte.Build.Execution;
using Lumyte.Build.Hosting;
using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Checks support executables use their isolated reference output rather than conventional bins.</summary>
public sealed class PreparedHelperIntegrationTests
{
    /// <summary>The production WebView helper stage consumes a prepared helper variant without rebuilding it.</summary>
    [Fact]
    public async Task WebViewHelperUsesPreparedReferenceOutputAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "prepared-helper-" + Guid.NewGuid().ToString("N"));
        string repository = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(repository, "Lumyte.slnx"))) { repository = Path.GetDirectoryName(repository)!; }
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
        try
        {
            void Write(string relative, string content)
            {
                string file = Path.Combine(root, relative); Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllText(file, content);
            }
            const string Helper = "samples/Lumyte.Documentation.Runner/Lumyte.Documentation.Runner.csproj";
            const string Consumer = "tests/UI/Lumyte.UI.WebView.Tests/Consumer.csproj";
            XElement stage = XDocument.Load(Path.Combine(repository, "tests/UI/Lumyte.UI.WebView.Tests/Lumyte.UI.WebView.Tests.props"))
                .Descendants("Target").Single(element => element.Attribute("Name")?.Value == "StagePublishedHelper");
            Write("tests/UI/Lumyte.UI.WebView.Tests/HelperStage.targets", new XElement("Project", stage).ToString());
            Write(Helper, "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework><AssemblyName>Lumyte.Documentation.Runner.Helper</AssemblyName></PropertyGroup></Project>");
            Write("samples/Lumyte.Documentation.Runner/Class.cs", "public class Helper {}");
            Write(Consumer, "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework><LumyteTestCategory>Integration</LumyteTestCategory></PropertyGroup><ItemGroup><ProjectReference Include='../../../" + Helper + "' AdditionalProperties='LumyteSamplePlatform=Helper' ReferenceOutputAssembly='false'/></ItemGroup><Import Project='HelperStage.targets'/></Project>");
            Write("tests/UI/Lumyte.UI.WebView.Tests/Class.cs", "public class Consumer {}");
            Write(".gitignore", "artifacts/\n**/bin/\n**/obj/\n");
            Write("Module.slnx", "<Solution><Properties Name='Lumyte.Module'><Property Name='Id' Value='fixture'/><Property Name='SchemaVersion' Value='1'/></Properties><Project Path='" + Helper + "'/><Project Path='" + Consumer + "'/></Solution>");
            await ProcessRunner.RunAsync("git", ["init", "-q"], root, default);
            await ProcessRunner.RunAsync("git", ["add", "."], root, default);
            await ProcessRunner.RunAsync("git", ["-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "fixture"], root, default);
            var source = new GitBuildSource(root);
            BuildPlan plan = await new BuildPlanner(root, dotnet, source).CreateAsync(new("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing)
            { BuildAll = true, Roots = [Consumer], IsolateVariantOutputs = true }, default);
            await new PlanExecutor(root, dotnetPath: dotnet, source: source).ExecuteAsync(plan, plan.Actions.Select(action => action.Id).ToImmutableArray(), default);
            PlannedAction consumer = plan.Actions.Single(action => action.ProjectPath == Consumer);
            string output = Path.Combine(root, consumer.OutputDirectories[0], "Helper/Lumyte.Documentation.Runner.Helper.dll");
            Assert.True(File.Exists(output), "Prepared helper was not deployed into the consuming test output.");
            Assert.False(Directory.Exists(Path.Combine(root, "samples/Lumyte.Documentation.Runner/bin")));
        }
        finally { if (Directory.Exists(root)) { Directory.Delete(root, true); } }
    }
}
