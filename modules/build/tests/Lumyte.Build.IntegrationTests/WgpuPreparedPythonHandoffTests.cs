using System.Collections.Immutable;
using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Lumyte.Build.Execution;
using Lumyte.Build.Native;
using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Checks the actual adapter-to-consumer interpreter handoff without building native code.</summary>
public sealed class WgpuPreparedPythonHandoffTests
{
    /// <summary>Prepared validation must use its bound interpreter and never invoke Setup; missing handoff stays blocked.</summary>
    [NativeRunnerFact]
    public async Task PreparedWgpuValidationUsesBoundPythonWithoutSetupAsync()
    {
        string repository = Repository();
        string root = Path.Combine(repository, "artifacts/tests/wgpu-python-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string? output = null, props = null;
        try
        {
            string hostPython = FindPython();
            string python = hostPython;
            if (!OperatingSystem.IsWindows())
            {
                python = Path.Combine(root, "python/python3");
                Directory.CreateDirectory(Path.GetDirectoryName(python)!);
                File.CreateSymbolicLink(python, hostPython);
            }
            string toolRoot = Path.Combine(root, "rust");
            Directory.CreateDirectory(Path.Combine(toolRoot, "bin"));
            Directory.CreateDirectory(Path.Combine(toolRoot, "lib/rustlib"));
            string cargo = Path.Combine(toolRoot, "bin", OperatingSystem.IsWindows() ? "cargo.exe" : "cargo");
            string rustc = Path.Combine(toolRoot, "bin", OperatingSystem.IsWindows() ? "rustc.exe" : "rustc");
            // Metadata-only prepared tools: any attempted compiler execution is invalid.
            File.WriteAllText(cargo, "fixture compiler must never execute");
            File.WriteAllText(rustc, "fixture compiler must never execute");
            string runner = Path.GetFullPath(Environment.GetEnvironmentVariable("LUMYTE_TEST_NATIVE_RUNNER")!);
            Type adapterType = Assembly.LoadFrom(runner).GetType("Lumyte.Build.LegacyNativeAdapter", true)!;
            object adapter = Activator.CreateInstance(adapterType, repository, Dotnet, true)!;
            JsonElement evaluation = JsonSerializer.SerializeToElement(new
            {
                Properties = new Dictionary<string, string>
                {
                    ["MSBuildAllProjects"] = Path.Combine(repository, "build/Targets/WgpuNative.targets"),
                    ["LumyteWgpuPython"] = python,
                    ["LumyteWgpuCargo"] = cargo,
                    ["LumyteWgpuRustc"] = rustc,
                },
            });
            var task = (Task<IReadOnlyList<NativeBuildDefinition>>)adapterType.GetMethod("ReadAsync")!.Invoke(adapter,
                [repository, Path.Combine(repository, "src/Graphics/Lumyte.Graphics.Wgpu/Lumyte.Graphics.Wgpu.csproj"), new Dictionary<string, string>(), evaluation, CancellationToken.None])!;
            NativeBuildDefinition definition = Assert.Single(await task);
            string[] arguments = JsonSerializer.Deserialize<string[]>(definition.Options["Arguments"])!;
            Assert.Equal(python, arguments[Array.IndexOf(arguments, "--python") + 1]);
            Assert.Contains(Path.GetDirectoryName(python)!, JsonSerializer.Deserialize<string[]>(definition.Options["ToolInputs"])!);

            output = NativeBuildWorker.GetOutputDirectory(definition);
            string bundle = Path.Combine(output, "artifacts/bundle");
            Directory.CreateDirectory(bundle);
            Dictionary<string, string> declared = JsonSerializer.Deserialize<Dictionary<string, string>>(definition.Options["OutputFiles"])!;
            foreach (string file in declared.Values) { File.WriteAllText(Path.Combine(bundle, file), "fixture-only validation bytes"); }
            string binary = Path.Combine(bundle, declared.Values.Single(file => file.Contains("lumyte_wgpu_native", StringComparison.Ordinal)));
            string source = File.ReadAllText(Path.Combine(repository, "native/wgpu_native/build.py"));
            string Constant(string name) => Regex.Match(source, "^" + name + " = \\\"([a-f0-9]+)\\\"", RegexOptions.Multiline).Groups[1].Value;
            File.WriteAllText(Path.Combine(bundle, "provenance.json"), JsonSerializer.Serialize(new Dictionary<string, string>
            {
                ["upstreamCommit"] = Constant("COMMIT"),
                ["archiveSha256"] = Constant("ARCHIVE_SHA"),
                ["originalSourceSha256"] = Constant("ORIGINAL_SHA"),
                ["patchedSourceSha256"] = Constant("PATCHED_SHA"),
                ["hostRid"] = definition.RuntimeIdentifier,
                ["binarySha256"] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(binary))).ToLowerInvariant(),
            }));
            var inventory = new NativeProducerInventory(1, declared.ToDictionary(pair => pair.Key, pair => "artifacts/bundle/" + pair.Value), [], new Dictionary<string, string>());
            File.WriteAllText(Path.Combine(output, "native-outputs.json"), JsonSerializer.Serialize(inventory));
            string project = Path.Combine(root, "consumer.proj");
            string relativeProject = Path.GetRelativePath(repository, project).Replace('\\', '/');
            var action = new PlannedAction("wgpu-python-consumer-" + Guid.NewGuid().ToString("N"), ActionKind.Build, relativeProject, "Release", "fixture", [], [])
            {
                Payload = JsonSerializer.Serialize(new[] { definition }),
                OutputDirectories = [Path.GetRelativePath(repository, Path.Combine(root, "bin")).Replace('\\', '/')],
                Properties = ImmutableDictionary<string, string>.Empty,
            };
            var plan = new BuildPlan(1, "fixture", "fixture", Fingerprint.Compute([]), [action]) { RepositoryRoot = repository };
            props = NativeConsumer.WriteProps(repository, plan, action)!;
            string sentinel = Path.Combine(root, "setup-invoked");
            WriteConsumer(project, props);
            (int Exit, string Text) valid = await RunAsync(project);
            Assert.True(valid.Exit == 0, valid.Text);
            Assert.Contains("Verified corrected native artifact:", valid.Text, StringComparison.Ordinal);
            Assert.False(File.Exists(sentinel));
            var projected = XDocument.Load(props);
            Assert.Equal(python, Assert.Single(projected.Descendants("LumyteWgpuPython")).Value);
            Assert.Empty(projected.Descendants("LumyteNativeActionAuthorized"));
            byte[] originalBinary = File.ReadAllBytes(binary);
            File.AppendAllText(binary, "tampered fixture bytes");
            (int Exit, string Text) tampered = await RunAsync(project);
            Assert.NotEqual(0, tampered.Exit);
            Assert.Contains("binary SHA-256 mismatch", tampered.Text, StringComparison.Ordinal);
            Assert.False(File.Exists(sentinel));
            File.WriteAllBytes(binary, originalBinary);
            projected.Descendants("LumyteWgpuPython").Remove();
            string missingProps = Path.Combine(root, "missing-python.props");
            projected.Save(missingProps);
            WriteConsumer(project, missingProps);
            (int Exit, string Text) missing = await RunAsync(project);
            Assert.NotEqual(0, missing.Exit);
            Assert.Contains("refused implicit native compilation", missing.Text, StringComparison.Ordinal);
            Assert.False(File.Exists(sentinel));

            void WriteConsumer(string file, string prepared)
            {
                new XDocument(new XElement("Project",
                    new XElement("Import", new XAttribute("Project", prepared)),
                    new XElement("PropertyGroup", new XElement("LumytePlanExecution", "true"), new XElement("LumytePlannedProject", file),
                        new XElement("NETCoreSdkRuntimeIdentifier", definition.RuntimeIdentifier), new XElement("LumyteWgpuPackageRoot", Path.Combine(root, "package"))),
                    new XElement("Import", new XAttribute("Project", Path.Combine(repository, "build/Targets/WgpuNative.targets"))),
                    new XElement("PropertyGroup", new XElement("_LumyteParleyBuildCommand", "echo setup > \"" + sentinel + "\" && exit 97")),
                    new XElement("Import", new XAttribute("Project", Path.Combine(repository, "modules/build/src/Lumyte.Build/MSBuild/Lumyte.PlanGuard.targets"))),
                    new XElement("Target", new XAttribute("Name", "Verify"), new XAttribute("DependsOnTargets", "ValidateLumyteWgpuNative")))).Save(file);
            }
        }
        finally
        {
            if (props is not null && File.Exists(props)) { File.Delete(props); }
            if (output is not null && Directory.Exists(output)) { Directory.Delete(output, true); }
            Directory.Delete(root, true);
        }
    }

    private static string Repository()
    {
        string? path = AppContext.BaseDirectory;
        while (path is not null && !File.Exists(Path.Combine(path, "build/Targets/WgpuNative.targets"))) { path = Path.GetDirectoryName(path); }
        return path ?? throw new DirectoryNotFoundException("Keep isolated artifacts beneath the repository.");
    }
    private static string Dotnet => Environment.GetEnvironmentVariable("DOTNET_HOST_PATH")
        ?? Path.GetFullPath(Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"));
    private static string FindPython()
    {
        string? configured = Environment.GetEnvironmentVariable("LUMYTE_TEST_PYTHON");
        if (configured is not null) { return Path.GetFullPath(configured); }
        foreach (string name in OperatingSystem.IsWindows() ? new[] { "python.exe", "python3.exe" } : new[] { "python3", "python" })
        {
            string? path = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator).Select(directory => Path.Combine(directory, name)).FirstOrDefault(File.Exists);
            if (path is not null) { return Path.GetFullPath(path); }
        }
        throw new FileNotFoundException("Set LUMYTE_TEST_PYTHON to an existing interpreter; tests never provision one.");
    }
    private static async Task<(int Exit, string Text)> RunAsync(string project)
    {
        var start = new ProcessStartInfo(Dotnet) { WorkingDirectory = Path.GetDirectoryName(project)!, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string argument in new[] { "msbuild", project, "-nologo", "-t:Verify", "-v:minimal" }) { start.ArgumentList.Add(argument); }
        start.Environment["PYTHONDONTWRITEBYTECODE"] = "1";
        using Process process = Process.Start(start)!;
        Task<string> stdout = process.StandardOutput.ReadToEndAsync(), stderr = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, await stdout + await stderr);
    }
}
