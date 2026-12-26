using System.Text;
using Fallout.Common;
using Lumyte.Build.Native;

namespace Lumyte.Build;

internal sealed partial class Build
{
    private const string NativeToolchain = "1.99.1";
    private const string WasmToolchain = "nightly-2026-10-20";

    [Parameter("Output directory for native libraries and Cargo intermediates.")]
    public string? Output { get; set; }

    [Parameter("Rust toolchain override.")]
    public string? Toolchain { get; set; }

    [Parameter("Emscripten SDK tools directory from the .NET wasm-tools workload.")]
    public string? Emsdk { get; set; }

    [Parameter("Emscripten cache from the .NET wasm-tools workload.")]
    public string? Cache { get; set; }

    [Parameter("Node.js executable from the .NET wasm-tools workload.")]
    public string? Node { get; set; }

    [Parameter("Explicit Python executable; otherwise a private verified runtime is provisioned.")]
    public string? Python { get; set; }

    [Parameter("File receiving the resolved private Python executable for MSBuild.")]
    public string? PythonPathFile { get; set; }

    [Parameter("Cargo executable override; specify Rustc as well to use an existing compiler directly.")]
    public string? Cargo { get; set; }

    [Parameter("Rustc executable override paired with Cargo.")]
    public string? Rustc { get; set; }

    [Parameter("Rustup executable override for explicit setup targets.")]
    public string? Rustup { get; set; }

    private Task TestRustAsync() => RunRustTestsAsync();

    private async Task PrepareWasmToolsAsync()
    {
        if (string.IsNullOrWhiteSpace(PythonPathFile))
        {
            throw new ArgumentException("Setup --setup-tool wasm-python requires --python-path-file.");
        }

        string python = await PythonRuntime.ResolveAsync(RepositoryDirectory, Emsdk, Python).ConfigureAwait(false);
        string destination = Path.GetFullPath(PythonPathFile);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        await File.WriteAllTextAsync(destination, python + Environment.NewLine, new UTF8Encoding(false)).ConfigureAwait(false);
        Console.WriteLine($"Emscripten Python: {python}");
    }


    private static string FindExecutable(string name)
    {
        string filename = name + (OperatingSystem.IsWindows() ? ".exe" : string.Empty);
        foreach (string directory in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator))
        {
            string path = Path.Combine(directory, filename);
            if (File.Exists(path))
            {
                return path;
            }
        }

        throw new FileNotFoundException($"{name} must be on PATH or supplied explicitly.");
    }

    private async Task SetupAsync(bool wasm)
    {
        string selected = Toolchain ?? (wasm ? WasmToolchain : NativeToolchain);
        if (Rustup is string rustup)
        {
            var arguments = new List<string> { "toolchain", "install", selected, "--profile", "minimal" };
            if (wasm)
            {
                arguments.AddRange(["--component", "rust-src"]);
            }

            await ProcessRunner.RunAsync(rustup, arguments, RepositoryDirectory).ConfigureAwait(false);
        }
        else
        {
            await RustToolchain.ResolveAsync(RepositoryDirectory, selected, wasm).ConfigureAwait(false);
        }
    }

    private Task RunRustTestsAsync() => WithPlanCancellationAsync(async token =>
    {
        if (NativeProject is null) { throw new ArgumentException("Cargo tests require --native-project with project-owned Cargo declarations."); }
        string project = Path.GetFullPath(NativeProject, RepositoryDirectory);
        IReadOnlyList<NativeBuildDefinition> declarations = await ReadNativeDefinitionsAsync(project, token).ConfigureAwait(false);
        NativeBuildDefinition[] selected = declarations.Where(item => item.Kind == "Cargo" && (NativeDefinition is null || item.Id == NativeDefinition)).ToArray();
        if (selected.Length == 0) { throw new InvalidOperationException("No matching Cargo test declaration."); }
        foreach (NativeBuildDefinition declaration in selected)
        {
            string cargo = declaration.Options["CargoExecutable"];
            string output = Path.GetFullPath(Output ?? Path.Combine(RepositoryDirectory, "artifacts/native-tests", Planning.Fingerprint.Hash(declaration.ProjectPath + declaration.Id)));
            var args = new List<string> { "test", "--locked", "--manifest-path", declaration.Source, "--package", declaration.Options["Package"], "--profile", declaration.Options["Profile"], "--target-dir", output };
            if (NoRestore) { args.Add("--offline"); }
            if (declaration.Options.GetValueOrDefault("ArtifactKind") == "bin") { args.AddRange(["--bin", declaration.Options["Binary"]]); }
            await NativeProcess.RunAsync(cargo, args, RepositoryDirectory, NativeOutputResolver.Environment(declaration, output), token).ConfigureAwait(false);
        }
    });
}
