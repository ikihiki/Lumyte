using System.Xml.Linq;
using Lumyte.Build.Native;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Runs unregistered Cargo packages through the standard native declaration and cache path.</summary>
public sealed class CargoExecutableCacheTests
{
    /// <summary>A Cargo binary builds, restores without compilation, and preserves its executable output.</summary>
    [NativeRunnerFact]
    public async Task ArbitraryCargoExecutableRestoresWithoutProjectRegistrationAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "generic-cargo-exe-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "native/src"));
        string repository = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(repository, "modules/build/src/Lumyte.Build/MSBuild/Lumyte.Native.targets")))
        { repository = Path.GetDirectoryName(repository) ?? throw new DirectoryNotFoundException(); }
        string dotnet = Path.Combine(Environment.GetEnvironmentVariable("DOTNET_ROOT")!, OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet");
        string cargo = Environment.GetEnvironmentVariable("LUMYTE_TEST_CARGO") ?? NativeBuildWorker.FindCargo(root);
        string executable = "unregistered-helper" + (OperatingSystem.IsWindows() ? ".exe" : "");
        try
        {
            File.WriteAllText(Path.Combine(root, "native/Cargo.toml"), "[package]\nname=\"not-in-any-build-catalog\"\nversion=\"0.1.0\"\nedition=\"2024\"\n[[bin]]\nname=\"unregistered-helper\"\npath=\"src/main.rs\"\n");
            File.WriteAllText(Path.Combine(root, "native/src/main.rs"), "fn main() { println!(\"42\"); }\n");
            await NativeProcess.RunAsync(cargo, ["generate-lockfile", "--manifest-path", Path.Combine(root, "native/Cargo.toml")], root,
                new Dictionary<string, string?> { ["RUSTUP_TOOLCHAIN"] = "1.99.1" });
            new XDocument(new XElement("Project",
                new XElement("PropertyGroup", new XElement("LumyteRepositoryRoot", root),
                    new XElement("LumyteNativeRunner", Environment.GetEnvironmentVariable("LUMYTE_TEST_NATIVE_RUNNER")), new XElement("IntermediateOutputPath", "obj/")),
                new XElement("ItemGroup", new XElement("LumyteCargoBuild", new XAttribute("Include", "native/Cargo.toml"),
                    new XElement("Id", "helper"), new XElement("Package", "not-in-any-build-catalog"), new XElement("Binary", "unregistered-helper"),
                    new XElement("ArtifactKind", "bin"), new XElement("Profile", "release")),
                    new XElement("LumyteNativeOutput", new XAttribute("Include", "Executable"), new XElement("Build", "helper"),
                        new XElement("Usage", "Runtime"), new XElement("Destination", executable))),
                new XElement("Import", new XAttribute("Project", Path.Combine(repository, "modules/build/src/Lumyte.Build/MSBuild/Lumyte.Native.targets"))),
                new XElement("Target", new XAttribute("Name", "Build"), new XAttribute("DependsOnTargets", "BuildLumyteDeclaredNative"),
                    new XElement("Copy", new XAttribute("SourceFiles", "@(_LumyteResolvedNativeOutput)"), new XAttribute("DestinationFolder", "bin/"))))).Save(Path.Combine(root, "Consumer.proj"));
            await Lumyte.Build.Execution.ProcessRunner.RunAsync(dotnet, ["msbuild", "Consumer.proj", "-t:Build", "-p:Configuration=Release"], root, default);
            string binary = Path.Combine(root, "bin", executable);
            Assert.Equal("42", (await NativeProcess.RunAsync(binary, [], root)).Trim());
            byte[] original = File.ReadAllBytes(binary);
            string output = Assert.Single(Directory.GetFiles(Path.Combine(root, "artifacts/native"), "native-outputs.json", SearchOption.AllDirectories));
            Directory.Delete(Path.GetDirectoryName(output)!, true);
            Directory.Delete(Path.Combine(root, "bin"), true);
            string warm = await Lumyte.Build.Execution.ProcessRunner.RunAsync(dotnet, ["msbuild", "Consumer.proj", "-t:Build", "-p:Configuration=Release", "-p:NoBuild=true"], root, default);
            Assert.Contains("Cache hit:", warm, StringComparison.Ordinal);
            Assert.DoesNotContain("Execute Build:", warm, StringComparison.Ordinal);
            Assert.Equal(original, File.ReadAllBytes(binary));
            Assert.Equal("42", (await NativeProcess.RunAsync(binary, [], root)).Trim());
        }
        finally { Directory.Delete(root, true); }
    }
}
