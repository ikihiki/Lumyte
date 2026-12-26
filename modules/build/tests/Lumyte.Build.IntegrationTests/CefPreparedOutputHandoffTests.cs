using System.Collections.Immutable;
using System.Text.Json;
using System.Xml.Linq;
using Lumyte.Build.Execution;
using Lumyte.Build.Native;
using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Checks that the actual CEF adapter uses a public, overridable consumer output property.</summary>
public sealed class CefPreparedOutputHandoffTests
{
    /// <summary>A prepared CEF executable is copied from its inventory without invoking the producer.</summary>
    [NativeRunnerFact]
    public async Task PreparedCefOutputUsesPublicPropertyWithoutProducerAsync()
    {
        if (!OperatingSystem.IsLinux()) { return; }
        string repository = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(repository, "src/UI/Lumyte.UI.WebView.Cef.Supervisor/Native.Build.targets")))
        { repository = Path.GetDirectoryName(repository) ?? throw new DirectoryNotFoundException(); }
        string root = Path.Combine(repository, "artifacts/tests/cef-handoff-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string? output = null, props = null;
        try
        {
            string dotnet = NativeDeclarationFixture.Dotnet;
            NativeBuildDefinition definition = Assert.Single(await NativeDeclarationFixture.ReadAsync("src/UI/Lumyte.UI.WebView.Cef.Supervisor/Native.proj"));
            output = NativeBuildWorker.GetOutputDirectory(definition);
            string staged = Path.Combine(output, "artifacts/Executable/lumyte-cef-supervisor");
            Directory.CreateDirectory(Path.GetDirectoryName(staged)!);
            File.WriteAllText(staged, "prepared fixture bytes");
            File.WriteAllText(Path.Combine(output, "native-outputs.json"), JsonSerializer.Serialize(new NativeProducerInventory(1,
                new Dictionary<string, string> { ["Executable"] = "artifacts/Executable/lumyte-cef-supervisor" }, [], new Dictionary<string, string>())));
            string project = Path.Combine(root, "consumer.proj");
            var action = new PlannedAction("cef-handoff-" + Guid.NewGuid().ToString("N"), ActionKind.Build,
                Path.GetRelativePath(repository, project).Replace('\\', '/'), "Release", "fixture", [], [])
            { Payload = JsonSerializer.Serialize(new[] { definition }), OutputDirectories = [Path.GetRelativePath(repository, Path.Combine(root, "bin"))], Properties = ImmutableDictionary<string, string>.Empty };
            var plan = new BuildPlan(1, "fixture", "fixture", Fingerprint.Compute([]), [action]) { RepositoryRoot = repository };
            props = NativeConsumer.WriteProps(repository, plan, action)!;
            Assert.Single(XDocument.Load(props).Descendants("LumyteCefSupervisorPath"));
            new XDocument(new XElement("Project",
                new XElement("Import", new XAttribute("Project", props)),
                new XElement("PropertyGroup", new XElement("LumytePlanExecution", "true"), new XElement("LumyteNativeSkip", "true"), new XElement("LumytePlannedProject", project)),
                new XElement("Import", new XAttribute("Project", Path.Combine(repository, "src/UI/Lumyte.UI.WebView.Cef.Supervisor/Native.Build.targets"))),
                new XElement("Import", new XAttribute("Project", Path.Combine(repository, "modules/build/src/Lumyte.Build/MSBuild/Lumyte.PlanGuard.targets"))),
                new XElement("Target", new XAttribute("Name", "_PrepareLumyteBuildInvocation")),
                new XElement("PropertyGroup", new XElement("_LumyteParleyBuildCommand", "command-must-never-run")),
                new XElement("Target", new XAttribute("Name", "Verify"), new XAttribute("DependsOnTargets", "BuildLumyteDeclaredNative"),
                    new XElement("Copy", new XAttribute("SourceFiles", "$(LumyteCefSupervisorPath)"), new XAttribute("DestinationFolder", Path.Combine(root, "copied")))))).Save(project);
            await ProcessRunner.RunAsync(dotnet, ["msbuild", project, "-nologo", "-t:Verify"], root, default);
            Assert.Equal("prepared fixture bytes", File.ReadAllText(Path.Combine(root, "copied/lumyte-cef-supervisor")));
        }
        finally
        {
            if (props is not null && File.Exists(props)) { File.Delete(props); }
            if (output is not null && Directory.Exists(output)) { Directory.Delete(output, true); }
            Directory.Delete(root, true);
        }
    }
}
