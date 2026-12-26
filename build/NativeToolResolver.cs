using System.Text.Json;

namespace Lumyte.Build;

/// <summary>Resolves build tools without knowing the names or paths of native projects.</summary>
internal sealed class NativeToolResolver(string canonicalRoot)
{
    internal async Task<(RustToolchain Toolchain, string Sysroot)> RustAsync(string selected, bool wasm, bool preparedOnly, string? cargoOverride = null, string? rustcOverride = null)
    {
        bool cargoSet = !string.IsNullOrWhiteSpace(cargoOverride), rustcSet = !string.IsNullOrWhiteSpace(rustcOverride);
        if (cargoSet != rustcSet) { throw new ArgumentException("Declared CargoExecutable and RustcExecutable must be supplied together."); }
        if (cargoSet)
        {
            string cargo = Path.GetFullPath(cargoOverride!, canonicalRoot), rustc = Path.GetFullPath(rustcOverride!, canonicalRoot);
            if (!File.Exists(cargo) || !File.Exists(rustc)) { throw new FileNotFoundException("The explicitly declared Rust executable is missing."); }
            string qualified = QualifiedToolchain(selected);
            var environment = new Dictionary<string, string> { ["RUSTUP_TOOLCHAIN"] = qualified };
            foreach (string name in new[] { "CARGO_HOME", "RUSTUP_HOME" })
            { if (Environment.GetEnvironmentVariable(name) is { Length: > 0 } value) { environment[name] = value; } }
            string customSysroot = Path.GetDirectoryName(Path.GetDirectoryName(rustc))!;
            bool Ready(string path) => Directory.Exists(Path.Combine(path, "lib/rustlib")) && (!wasm || File.Exists(Path.Combine(path, "lib/rustlib/src/rust/library/Cargo.toml")));
            if (!Ready(customSysroot))
            {
                if (preparedOnly) { throw new InvalidOperationException("Native --no-build requires an already prepared compiler sysroot; declare concrete compiler executables rather than unbound shims."); }
                customSysroot = (await ProcessRunner.RunAsync(rustc, ["--print", "sysroot"], canonicalRoot,
                    environment.ToDictionary(pair => pair.Key, pair => (string?)pair.Value), captureOutput: true).ConfigureAwait(false)).Trim();
            }
            if (!Ready(customSysroot)) { throw new DirectoryNotFoundException("The explicitly selected Rust sysroot is incomplete: " + customSysroot); }
            return (new RustToolchain(cargo, rustc, "", qualified, environment), customSysroot);
        }
        if (preparedOnly) { return ResolvePreparedRust(selected, wasm); }
        RustToolchain rust = await RustToolchain.ResolveAsync(canonicalRoot, selected, wasm).ConfigureAwait(false);
        string sysroot = (await ProcessRunner.RunAsync(rust.RustcPath, [$"+{rust.Toolchain}", "--print", "sysroot"],
            canonicalRoot, rust.EnvironmentOverrides.ToDictionary(pair => pair.Key, pair => (string?)pair.Value), captureOutput: true).ConfigureAwait(false)).Trim();
        return (rust, sysroot);
    }

    internal async Task<string> PythonAsync(string? sdk, string? explicitPath, bool preparedOnly)
        => preparedOnly ? ResolvePreparedPython(sdk, explicitPath) : await PythonRuntime.ResolveAsync(canonicalRoot, sdk, explicitPath).ConfigureAwait(false);

    internal static string[] DeclaredToolInputs(Lumyte.Build.Native.NativeBuildDefinition definition)
    {
        string text = definition.Options.GetValueOrDefault("ToolInputs", "");
        string[] paths = text.StartsWith('[') ? JsonSerializer.Deserialize<string[]>(text) ?? [] : text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (paths.Any(string.IsNullOrWhiteSpace)) { throw new InvalidDataException("Declared native tool inputs cannot contain empty paths; restore required tool packages first."); }
        return paths.Select(path => Path.IsPathRooted(path) || path.Contains("{root}", StringComparison.Ordinal)
            ? path : "{root}/" + Path.GetRelativePath(definition.RepositoryRoot, Path.GetFullPath(path, Path.GetDirectoryName(definition.ProjectPath)!)).Replace('\\', '/')).ToArray();
    }

    internal static string PythonPayload(string executable)
    {
        string directory = Path.GetDirectoryName(Path.GetFullPath(executable))!;
        string parent = Path.GetDirectoryName(directory)!;
        if (Path.GetFileName(directory) == "bin" && Directory.Exists(Path.Combine(parent, "lib"))) { return parent; }
        return directory;
    }

    internal static void BindToolProperties(Dictionary<string, string> options, IReadOnlyDictionary<string, string> tools)
    {
        if (!options.TryGetValue("ToolProperties", out string? text)) { return; }
        Dictionary<string, string> requested = JsonSerializer.Deserialize<Dictionary<string, string>>(text) ?? throw new InvalidOperationException("Invalid ToolProperties map.");
        Dictionary<string, string> properties = options.TryGetValue("ConstantProperties", out string? existing) ? JsonSerializer.Deserialize<Dictionary<string, string>>(existing)! : new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((string property, string tool) in requested)
        {
            if (!property.StartsWith("Lumyte", StringComparison.Ordinal) || property.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '_') || !tools.TryGetValue(tool, out string? path))
            { throw new InvalidOperationException("Unknown tool property binding: " + property); }
            properties.Add(property, path);
        }
        options["ConstantProperties"] = JsonSerializer.Serialize(properties);
    }

    internal static IEnumerable<string> CompilerInputs()
    {
        string[] commands = OperatingSystem.IsWindows() ? ["cl.exe", "link.exe", "lib.exe"] : ["cc", "c++", "ar", "ld"];
        foreach (string variable in new[] { "CC", "CXX", "AR" })
        {
            if (Environment.GetEnvironmentVariable(variable) is { Length: > 0 } command)
            {
                string? selected = File.Exists(command) ? Path.GetFullPath(command) : (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
                    .Select(directory => Path.Combine(directory, command + (OperatingSystem.IsWindows() && !command.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? ".exe" : ""))).FirstOrDefault(File.Exists);
                if (selected is null) { throw new InvalidOperationException("Declare a concrete compiler executable, not an unresolved command/argument string: " + variable); }
                yield return selected;
            }
        }
        foreach (string name in commands)
        {
            string? file = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator).Select(directory => Path.Combine(directory, name)).FirstOrDefault(File.Exists);
            if (file is not null) { yield return file; }
        }
        if (OperatingSystem.IsLinux())
        {
            foreach (string path in new[] { "/etc/os-release", "/var/lib/dpkg/status" })
            { if (File.Exists(path)) { yield return path; } }
        }
        foreach (string name in new[] { "INCLUDE", "LIB", "LIBPATH", "CPATH", "C_INCLUDE_PATH", "CPLUS_INCLUDE_PATH", "LIBRARY_PATH" })
        {
            foreach (string path in (Environment.GetEnvironmentVariable(name) ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            { if (Directory.Exists(path)) { yield return Path.GetFullPath(path); } }
        }
        foreach (string name in new[] { "LIBCLANG_PATH", "SDKROOT", "WindowsSdkDir", "VCToolsInstallDir" })
        {
            if (Environment.GetEnvironmentVariable(name) is { Length: > 0 } path && Directory.Exists(path)) { yield return Path.GetFullPath(path); }
        }
    }

    private (RustToolchain Toolchain, string Sysroot) ResolvePreparedRust(string selected, bool wasm)
    {
        string executable(string name) => name + (OperatingSystem.IsWindows() ? ".exe" : "");
        string tools = Path.Combine(canonicalRoot, "artifacts", "build", "tools");
        string? configuredCargo = Environment.GetEnvironmentVariable("CARGO_HOME");
        string? configuredRustup = Environment.GetEnvironmentVariable("RUSTUP_HOME");
        string? ambient = string.IsNullOrWhiteSpace(configuredCargo) ? null : Path.Combine(Path.GetFullPath(configuredCargo), "bin", executable("rustup"));
        if (ambient is null || !File.Exists(ambient))
        {
            ambient = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
                .Select(directory => Path.Combine(directory, executable("rustup"))).FirstOrDefault(File.Exists);
        }
        string rustupHome = string.IsNullOrWhiteSpace(configuredRustup) ? Path.Combine(tools, "rustup") : Path.GetFullPath(configuredRustup);
        string cargoHome = string.IsNullOrWhiteSpace(configuredCargo) ? Path.Combine(tools, "cargo") : Path.GetFullPath(configuredCargo);
        var environment = new Dictionary<string, string>();
        string rustup;
        if (ambient is not null && HasPreparedSysroot(string.IsNullOrWhiteSpace(configuredRustup) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".rustup") : rustupHome, selected, wasm))
        {
            rustup = ambient;
            rustupHome = string.IsNullOrWhiteSpace(configuredRustup) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".rustup") : rustupHome;
        }
        else
        {
            rustup = Path.Combine(tools, "cargo", "bin", executable("rustup"));
            if (!File.Exists(rustup) && ambient is not null)
            {
                rustup = ambient;
            }
            environment["RUSTUP_HOME"] = rustupHome;
            environment["CARGO_HOME"] = cargoHome;
        }
        string qualified = QualifiedToolchain(selected);
        string sysroot = Path.Combine(rustupHome, "toolchains", qualified);
        string bin = Path.GetDirectoryName(rustup)!;
        if (!File.Exists(Path.Combine(bin, executable("cargo"))) || !File.Exists(Path.Combine(bin, executable("rustc"))))
        {
            bin = Path.Combine(tools, "rust-shims");
        }
        string cargo = Path.Combine(bin, executable("cargo")), rustc = Path.Combine(bin, executable("rustc"));
        if (!File.Exists(rustup) || !File.Exists(cargo) || !File.Exists(rustc) || !HasPreparedSysroot(rustupHome, selected, wasm))
        {
            throw new InvalidOperationException("Native --no-build requires an already prepared Rust toolchain; setup, downloads and shim creation are disabled.");
        }
        if (!string.IsNullOrWhiteSpace(configuredCargo)) { environment["CARGO_HOME"] = Path.GetFullPath(configuredCargo); }
        if (!string.IsNullOrWhiteSpace(configuredRustup)) { environment["RUSTUP_HOME"] = Path.GetFullPath(configuredRustup); }
        environment["PATH"] = bin + Path.PathSeparator + (Environment.GetEnvironmentVariable("PATH") ?? "");
        return (new RustToolchain(cargo, rustc, rustup, qualified, environment), sysroot);
    }

    private static string QualifiedToolchain(string selected)
    {
        if (selected.Length == 0 || selected.Length > 128 || !char.IsAsciiLetterOrDigit(selected[0]) || selected.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not '.' and not '-' and not '_'))
        {
            throw new ArgumentException("Invalid Rust toolchain.", nameof(selected));
        }
        bool official = selected is "stable" or "beta" or "nightly" || Version.TryParse(selected, out _);
        official |= selected.StartsWith("nightly-", StringComparison.Ordinal) && DateOnly.TryParseExact(selected.AsSpan(8), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out _);
        if (!official)
        {
            return selected;
        }
        string arch = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture switch
        {
            System.Runtime.InteropServices.Architecture.X64 => "x86_64",
            System.Runtime.InteropServices.Architecture.Arm64 => "aarch64",
            _ => throw new PlatformNotSupportedException("Private Rust requires x64 or arm64."),
        };
        return selected + "-" + arch + (OperatingSystem.IsWindows() ? "-pc-windows-msvc" : OperatingSystem.IsMacOS() ? "-apple-darwin" : "-unknown-linux-gnu");
    }

    private static bool HasPreparedSysroot(string home, string selected, bool wasm)
    {
        string sysroot = Path.Combine(home, "toolchains", QualifiedToolchain(selected));
        return File.Exists(Path.Combine(sysroot, "bin", OperatingSystem.IsWindows() ? "rustc.exe" : "rustc")) &&
            (!wasm || File.Exists(Path.Combine(sysroot, "lib", "rustlib", "src", "rust", "library", "Cargo.toml")));
    }

    private string PreparedSysroot(string rustc, string selected, bool wasm)
    {
        string directory = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(rustc)))!;
        if (Directory.Exists(Path.Combine(directory, "lib", "rustlib")) && (!wasm || File.Exists(Path.Combine(directory, "lib/rustlib/src/rust/library/Cargo.toml"))))
        {
            return directory;
        }
        return ResolvePreparedRust(selected, wasm).Sysroot;
    }

    private string ResolvePreparedPython(string? sdk, string? explicitPath)
    {
        explicitPath ??= Environment.GetEnvironmentVariable("LUMYTE_PYTHON");
        if (!string.IsNullOrWhiteSpace(explicitPath))
        {
            string path = Path.GetFullPath(explicitPath);
            return File.Exists(path) ? path : throw new FileNotFoundException("Native --no-build requires an existing Python interpreter.", path);
        }
        if (!string.IsNullOrWhiteSpace(sdk))
        {
            string? bundled = new[] { "python/python.exe", "python/bin/python3", "python/bin/python" }.Select(path => Path.Combine(sdk, path)).FirstOrDefault(File.Exists);
            if (bundled is not null)
            {
                return bundled;
            }
        }
        string rid = (OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : "linux") + "-" + System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant();
        using Stream metadata = typeof(NativeToolResolver).Assembly.GetManifestResourceStream("Lumyte.Build.PythonRuntimes.json") ?? throw new InvalidOperationException("Pinned Python metadata missing.");
        using var document = JsonDocument.Parse(metadata);
        JsonElement runtime = document.RootElement.GetProperty(rid);
        string directory = Path.Combine(canonicalRoot, "artifacts/build/tools/python", rid, runtime.GetProperty("Version").GetString()!);
        string executable = Path.Combine(directory, runtime.GetProperty("Executable").GetString()!);
        string marker = Path.Combine(directory, ".verified-sha256");
        if (!File.Exists(executable) || !File.Exists(marker) || File.ReadAllText(marker).Trim() != runtime.GetProperty("Sha256").GetString())
        {
            throw new InvalidOperationException("Native --no-build requires an already verified Python runtime; downloads are disabled.");
        }
        return executable;
    }

}
