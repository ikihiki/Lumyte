using System.Text.Json;
using System.Xml.Linq;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Exercises project-owned Python producers without a product registry.</summary>
public sealed class PythonProducerCacheTests
{
    /// <summary>Custom script artifacts and tool/output properties survive compiler-free cache restoration.</summary>
    [NativeRunnerFact]
    public Task ArbitraryPythonProducerRestoresWithDeclaredPropertiesAsync() => RunAsync(false);

    /// <summary>Optional Rust tools are bound to the requested toolchain, not the caller's default rustup selection.</summary>
    [NativeRunnerFact]
    public Task PythonProducerUsesBoundRustToolchainWithoutImplicitInstallAsync() => RunAsync(true);

    /// <summary>Deleted tracked inputs remain represented as missing during direct native planning.</summary>
    [NativeRunnerFact]
    public Task DirectPythonProducerAcceptsDeletedTrackedInputsAsync() => RunAsync(false, true);

    private static async Task RunAsync(bool withRust, bool deletedTrackedInput = false)
    {
        string root = Path.Combine(Path.GetTempPath(), "generic-python-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "native"));
        string repository = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(repository, "modules/build/src/Lumyte.Build/MSBuild/Lumyte.Native.targets")))
        { repository = Path.GetDirectoryName(repository) ?? throw new DirectoryNotFoundException(); }
        string dotnet = Path.Combine(Environment.GetEnvironmentVariable("DOTNET_ROOT")!, OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet");
        string? python = Environment.GetEnvironmentVariable("LUMYTE_TEST_PYTHON");
        string runtimes = Path.Combine(repository, "artifacts/build/tools/python");
        if (python is null && Directory.Exists(runtimes))
        {
            python = Directory.EnumerateFiles(runtimes, OperatingSystem.IsWindows() ? "python.exe" : "python3", SearchOption.AllDirectories).FirstOrDefault();
        }
        try
        {
            File.WriteAllText(Path.Combine(root, "native/produce.py"),
                "import os, pathlib, sys\nif sys.argv[3] == 'rust':\n assert os.environ['RUSTUP_TOOLCHAIN'].startswith('1.99.1')\n assert os.environ['RUSTUP_AUTO_INSTALL'] == '0'\noutput = pathlib.Path(sys.argv[1])\noutput.mkdir(parents=True, exist_ok=True)\n(output / 'answer.txt').write_text(sys.argv[2], encoding='utf-8')\n");
            new XDocument(new XElement("Project",
                new XElement("PropertyGroup", new XElement("LumyteRepositoryRoot", root),
                    new XElement("LumyteNativeRunner", Environment.GetEnvironmentVariable("LUMYTE_TEST_NATIVE_RUNNER")),
                    new XElement("IntermediateOutputPath", "obj/"), new XElement("FixtureValue", new XAttribute("Condition", "'$(FixtureValue)' == ''"), "13")),
                new XElement("ItemGroup",
                    new XElement("LumytePythonBuild", new XAttribute("Include", "native/produce.py"),
                        new XElement("Id", "unregistered-script"),
                        new XElement("PythonExecutable", python ?? ""),
                        new XElement("RustToolchain", withRust ? "1.99.1" : ""),
                        new XElement("Arguments", JsonSerializer.Serialize(new[] { "{output}", "$(FixtureValue)", withRust ? "rust" : "python" })),
                        new XElement("Artifacts", JsonSerializer.Serialize(new Dictionary<string, string> { ["Answer"] = "answer.txt" })),
                        new XElement("ToolProperties", JsonSerializer.Serialize(new Dictionary<string, string> { ["LumyteSelectedInterpreter"] = "Python" }))),
                    new XElement("LumyteNativeOutput", new XAttribute("Include", "Answer"),
                        new XElement("Build", "unregistered-script"), new XElement("Usage", "Runtime"),
                        new XElement("Property", "LumyteAnswerPath"), new XElement("Destination", "answer.txt"))),
                new XElement("Import", new XAttribute("Project", Path.Combine(repository, "modules/build/src/Lumyte.Build/MSBuild/Lumyte.Native.targets"))),
                new XElement("Target", new XAttribute("Name", "Build"), new XAttribute("DependsOnTargets", "BuildLumyteDeclaredNative"),
                    new XElement("Error", new XAttribute("Condition", "'$(LumyteAnswerPath)' == '' or !Exists('$(LumyteAnswerPath)')"),
                        new XAttribute("Text", "Declared artifact property was not bound.")),
                    new XElement("Error", new XAttribute("Condition", "'$(LumyteSelectedInterpreter)' == '' or !Exists('$(LumyteSelectedInterpreter)')"),
                        new XAttribute("Text", "Declared tool property was not bound.")),
                    new XElement("Copy", new XAttribute("SourceFiles", "$(LumyteAnswerPath)"), new XAttribute("DestinationFolder", "bin/"))))).Save(Path.Combine(root, "Consumer.proj"));
            if (deletedTrackedInput)
            {
                File.WriteAllText(Path.Combine(root, "removed.txt"), "tracked input");
                await Lumyte.Build.Execution.ProcessRunner.RunAsync("git", ["init", "-q"], root, default);
                await Lumyte.Build.Execution.ProcessRunner.RunAsync("git", ["add", "."], root, default);
                await Lumyte.Build.Execution.ProcessRunner.RunAsync("git", ["-c", "user.name=Fixture", "-c", "user.email=fixture@example.invalid", "commit", "-qm", "fixture"], root, default);
                File.Delete(Path.Combine(root, "removed.txt"));
            }
            await Lumyte.Build.Execution.ProcessRunner.RunAsync(dotnet, ["msbuild", "Consumer.proj", "-t:Build", "-p:Configuration=Release", "-p:FixtureValue=42"], root, default);
            Assert.Equal("42", File.ReadAllText(Path.Combine(root, "bin/answer.txt")));
            string inventory = Assert.Single(Directory.GetFiles(Path.Combine(root, "artifacts/native"), "native-outputs.json", SearchOption.AllDirectories));
            Directory.Delete(Path.GetDirectoryName(inventory)!, true);
            Directory.Delete(Path.Combine(root, "bin"), true);
            string warm = await Lumyte.Build.Execution.ProcessRunner.RunAsync(dotnet,
                ["msbuild", "Consumer.proj", "-t:Build", "-p:Configuration=Release", "-p:NoBuild=true", "-p:FixtureValue=42"], root, default);
            Assert.Contains("Cache hit:", warm, StringComparison.Ordinal);
            Assert.DoesNotContain("Execute Build:", warm, StringComparison.Ordinal);
            Assert.Equal("42", File.ReadAllText(Path.Combine(root, "bin/answer.txt")));
        }
        finally { Directory.Delete(root, true); }
    }
}
