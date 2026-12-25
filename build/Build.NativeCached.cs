using System.Collections.Immutable;
using System.Text.Json;
using Lumyte.Build.Modules;
using Lumyte.Build.Native;
using Lumyte.Build.Planning;

namespace Lumyte.Build;

internal sealed partial class Build
{
    private async Task BuildNativeCachedAsync()
    {
        string import = NativeBackend switch
        {
            "parley" => "ParleyNative",
            "parley-wasm" => "ParleyBrowser",
            "usvg" => "UsvgNative",
            "wgpu" => "WgpuNative",
            "direct3d12" => "Direct3D12Native",
            "cef-supervisor" => "CefSupervisor",
            "usvg-wasm" => "UsvgBrowserCli",
            _ => throw new ArgumentException("Invalid --native-backend.")
        };
        var properties = new Dictionary<string, string>
        {
            ["MSBuildAllProjects"] = Path.Combine(RepositoryDirectory, "build", "Targets", import + ".targets"),
            ["Configuration"] = Configuration,
            ["LumyteNativeCliBackend"] = NativeBackend,
            ["LumyteNativeToolchain"] = Toolchain ?? "1.99.1",
            ["RuntimeIdentifier"] = NativeBackend is "parley-wasm" or "usvg-wasm" ? "browser-wasm" : Runtime ?? "",
            ["LumyteParleyNativeToolchain"] = Toolchain ?? "1.99.1",
            ["LumyteParleyWasmToolchain"] = Toolchain ?? "nightly-2026-10-20",
            ["EmscriptenSdkToolsPath"] = Emsdk ?? "",
            ["EmscriptenCacheSdkCacheDir"] = Cache ?? "",
            ["EmscriptenNodeToolsPath"] = Node is null ? "" : Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(Node)))!,
            ["LumyteWgpuCargo"] = Cargo ?? "",
            ["LumyteWgpuRustc"] = Rustc ?? "",
            ["LumyteWgpuPython"] = Python ?? "",
            ["LumyteParleyPythonPath"] = Python ?? "",
            ["PkgMicrosoft_Direct3D_D3D12"] = AgilitySdkRoot ?? "",
            ["LumyteAgilityChannel"] = SelectedAgilityChannel,
        };
        using var evaluation = JsonDocument.Parse("{}");
        NativeBuildDefinition native = (await new LegacyNativeAdapter(RepositoryDirectory, DotNetExecutable, requirePreparedTools: NoBuild).ReadAsync(RepositoryDirectory, "build/_build.csproj", properties, evaluation.RootElement, CancellationToken.None).ConfigureAwait(false)).Single();
        string key = NativeBuildWorker.GetInputKey(native);
        var action = new PlannedAction("native:" + key, ActionKind.Build, "build/_build.csproj", native.Configuration + "|" + native.RuntimeIdentifier, key, [], ["Direct typed native producer"])
        {
            Worker = "Command",
            Affected = !NoBuild,
            OutputDirectories = [Path.GetRelativePath(RepositoryDirectory, NativeBuildWorker.GetOutputDirectory(native)).Replace('\\', '/')],
            Payload = JsonSerializer.Serialize(native),
        };
        ImmutableArray<InputFile> inputs = Fingerprint.Capture(RepositoryDirectory, ModuleCatalog.Files(RepositoryDirectory, "*"));
        RepositoryState state = await new Hosting.GitBuildSource(RepositoryDirectory).ReadStateAsync(CancellationToken.None).ConfigureAwait(false);
        var plan = new BuildPlan(1, state.HeadCommit, state.HeadCommit, Fingerprint.Compute(inputs), [action])
        {
            RepositoryRoot = RepositoryDirectory,
            Configuration = Configuration,
            Runtime = Runtime,
            MissingArtifacts = NoBuild ? MissingArtifactPolicy.RequirePrebuilt : MissingArtifactPolicy.BuildMissing,
            Inputs = inputs,
        };
        await CreatePlanExecutor().ExecuteAsync(plan, [action.Id], CancellationToken.None).ConfigureAwait(false);
        string destination = Path.GetFullPath(Output ?? NativeBackend switch
        {
            "parley" => Path.Combine(RepositoryDirectory, "artifacts/text-parley/native"),
            "parley-wasm" => Path.Combine(RepositoryDirectory, "artifacts/text-parley/wasm"),
            "wgpu" => Path.Combine(RepositoryDirectory, "artifacts/wgpu-native"),
            "usvg" => Path.Combine(RepositoryDirectory, "artifacts/svg-usvg/native"),
            "usvg-wasm" => Path.Combine(RepositoryDirectory, "artifacts/svg-usvg/wasm"),
            "cef-supervisor" => Path.Combine(RepositoryDirectory, "artifacts/cef-supervisor/native"),
            _ => Path.Combine(RepositoryDirectory, "artifacts/direct3d12", native.RuntimeIdentifier, SelectedAgilityChannel, Configuration),
        });
        Directory.CreateDirectory(destination);
        NativeBuildResult result = NativeBuildWorker.ReadResult(native);
        foreach (KeyValuePair<string, string> artifact in result.Artifacts)
        {
            string target = Path.Combine(destination, artifact.Key);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(artifact.Value, target, true);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(target, File.GetUnixFileMode(artifact.Value));
            }
        }
    }
}
