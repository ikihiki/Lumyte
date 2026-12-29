using System.Text.Json;
using Lumyte.Build.Native;

namespace Lumyte.Build.Cargo;

/// <summary>Builds the requested locked Cargo package and verifies its crate artifact.</summary>
/// <param name="executable">The executable used by this operation.</param>
public sealed class CargoWorker(string executable = "cargo")
{
    /// <summary>Performs execute asynchronously, observing cancellation.</summary>
    /// <param name="definition">The evaluated native producer and consumer declarations.</param>
    /// <param name="outputDirectory">The output directory used by this operation.</param>
    /// <param name="cancellationToken">The cancellation request for this operation.</param>
    public async Task<NativeBuildResult> ExecuteAsync(NativeBuildDefinition definition, string outputDirectory, CancellationToken cancellationToken = default)
    {
        if (definition.RuntimeIdentifier != "browser-wasm") { NativePaths.ValidateHost(definition.RuntimeIdentifier); }
        Directory.CreateDirectory(NativeOutputResolver.GeneratedDirectory(outputDirectory));
        Directory.CreateDirectory(outputDirectory);
        IReadOnlyDictionary<string, string> options = definition.Options;
        string triple = definition.RuntimeIdentifier switch
        {
            "linux-x64" => "x86_64-unknown-linux-gnu",
            "linux-arm64" => "aarch64-unknown-linux-gnu",
            "win-x64" => "x86_64-pc-windows-msvc",
            "win-arm64" => "aarch64-pc-windows-msvc",
            "osx-x64" => "x86_64-apple-darwin",
            "osx-arm64" => "aarch64-apple-darwin",
            "browser-wasm" => "wasm32-unknown-emscripten",
            _ => throw new InvalidOperationException("Unsupported Cargo RID; Browser requires its dedicated Emscripten worker.")
        };
        if (options.TryGetValue("TargetTriple", out string? requested) && requested != triple)
        {
            throw new InvalidOperationException("Cargo target triple does not match the validated RID.");
        }

        var args = new List<string>();

        string[] prefix = args.ToArray();
        args.AddRange(["metadata", "--format-version", "1", "--locked", "--manifest-path", definition.Source]);
        IReadOnlyDictionary<string, string?> environment = NativeOutputResolver.Environment(definition, outputDirectory);

        if (options.TryGetValue("RustToolchain", out string? toolchain) && System.Text.RegularExpressions.Regex.IsMatch(toolchain, @"^\d+\.\d+\.\d+$"))
        {
            foreach (string? tool in new[] { executable, options.GetValueOrDefault("RustcExecutable", "rustc") })
            {
                string version = await NativeProcess.RunAsync(tool, ["--version"], definition.RepositoryRoot, environment, cancellationToken);
                if (!version.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(toolchain))
                {
                    throw new InvalidOperationException("Native Rust tools do not match the pinned RustToolchain.");
                }
            }
        }
        string metadata = await NativeProcess.RunAsync(executable, args, definition.RepositoryRoot, environment, cancellationToken);
        using var doc = JsonDocument.Parse(metadata);
        JsonElement[] packages = doc.RootElement.GetProperty("packages").EnumerateArray().Where(p => p.GetProperty("name").GetString() == options["Package"]).ToArray();
        if (packages.Length != 1)
        {
            throw new InvalidOperationException("Cargo package is missing or ambiguous.");
        }

        JsonElement package = packages[0]; string? packageId = package.GetProperty("id").GetString();
        if (!package.GetProperty("targets").EnumerateArray().Any(t => t.GetProperty("crate_types").EnumerateArray().Any(k => k.GetString() == options["ArtifactKind"])
            && (options["ArtifactKind"] != "bin" || t.GetProperty("name").GetString() == options["Binary"])))
        {
            throw new InvalidOperationException("Cargo package has no requested target and crate kind.");
        }

        args = [.. prefix, "build", "--manifest-path", definition.Source, "--package", options["Package"], "--profile", options["Profile"], "--target", triple, "--locked", "--target-dir", Path.Combine(outputDirectory, "cargo"), "--message-format=json-render-diagnostics"];
        if (options["ArtifactKind"] == "bin") { args.AddRange(["--bin", options["Binary"]]); }
        else
        {
            args[prefix.Length] = "rustc";
            args.AddRange(["--lib", "--crate-type", options["ArtifactKind"]]);
        }
        if (options.TryGetValue("BuildStd", out string? buildStd) && buildStd.Length > 0)
        {
            if (definition.RuntimeIdentifier != "browser-wasm" || options["ArtifactKind"] != "staticlib")
            { throw new InvalidOperationException("This Cargo BuildStd adapter requires a Browser static library."); }
            args.Add("-Zbuild-std=" + buildStd.Replace(';', ','));
        }
        if (options.TryGetValue("Features", out string? features) && features.Length > 0)
        {
            args.AddRange(["--features", features.Replace(';', ',')]);
        }

        if (options.TryGetValue("NoDefaultFeatures", out string? noDefault) && bool.Parse(noDefault))
        {
            args.Add("--no-default-features");
        }

        string output = await NativeProcess.RunAsync(executable, args, definition.RepositoryRoot, environment, cancellationToken);
        var candidates = new HashSet<string>(StringComparer.Ordinal);
        var auxiliary = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            using var message = JsonDocument.Parse(line); JsonElement m = message.RootElement;
            if (!m.TryGetProperty("reason", out JsonElement reason) || reason.GetString() != "compiler-artifact" || m.GetProperty("package_id").GetString() != packageId)
            {
                continue;
            }

            if (!m.GetProperty("target").GetProperty("crate_types").EnumerateArray().Any(k => k.GetString() == options["ArtifactKind"]))
            {
                continue;
            }

            if (options["ArtifactKind"] == "bin")
            {
                if (m.GetProperty("target").GetProperty("name").GetString() == options["Binary"]
                    && m.TryGetProperty("executable", out JsonElement executablePath) && executablePath.ValueKind == JsonValueKind.String)
                { candidates.Add(NativePaths.Resolve(outputDirectory, outputDirectory, executablePath.GetString()!)); }
                continue;
            }
            foreach (JsonElement filename in m.GetProperty("filenames").EnumerateArray())
            {
                string file = filename.GetString()!; string extension = Path.GetExtension(file);
                string? role = extension == ".pdb" ? "DebugSymbols" : options["ArtifactKind"] == "cdylib" && extension == ".lib" ? "ImportLibrary" : null;
                if (role is not null && File.Exists(file))
                {
                    string artifact = NativePaths.Resolve(outputDirectory, outputDirectory, file);
                    if (auxiliary.TryGetValue(role, out string? prior) && prior != artifact)
                    {
                        throw new InvalidOperationException("Cargo auxiliary artifact is ambiguous.");
                    }

                    auxiliary[role] = artifact;
                }
                if (options["ArtifactKind"] == "cdylib" ? extension is ".dll" or ".so" or ".dylib" : extension is ".a" or ".lib")
                {
                    candidates.Add(NativePaths.Resolve(outputDirectory, outputDirectory, file));
                }
            }
        }
        if (candidates.Count != 1 || !File.Exists(candidates.Single()))
        {
            throw new InvalidOperationException("Cargo artifact is missing or ambiguous.");
        }

        auxiliary[options["ArtifactKind"] == "bin" ? "Executable" : "Library"] = candidates.Single();
        if (options.GetValueOrDefault("IncludeStandardLibraryNotices") == "true")
        {
            string sysroot = options.GetValueOrDefault("RustSysroot") ?? (await NativeProcess.RunAsync(options.GetValueOrDefault("RustcExecutable", "rustc"),
                ["--print", "sysroot"], definition.RepositoryRoot, environment, cancellationToken)).Trim();
            string notices = Path.Combine(sysroot, "share/doc/rust/COPYRIGHT-library.html");
            if (!File.Exists(notices)) { throw new FileNotFoundException("The selected Rust toolchain's standard-library notices are missing.", notices); }
            string destination = Path.Combine(outputDirectory, "legal/COPYRIGHT-library.html");
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(notices, destination, true);
            auxiliary["StandardLibraryNotices"] = destination;
        }
        return NativeOutputResolver.Resolve(definition, outputDirectory, auxiliary);
    }
}
