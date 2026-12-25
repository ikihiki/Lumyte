using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Lumyte.Build.Native;
using Lumyte.Build.Planning;

namespace Lumyte.Build;

/// <summary>Adapts active repository imports to artifact-producing commands, not whole build jobs.</summary>
internal sealed class LegacyNativeAdapter(string canonicalRoot, string dotnetExecutable, bool requirePreparedTools = false) : IProjectBuildAdapter
{
    internal static readonly string[] PropertyNames =
    [
        "LumyteBuildParleyNative", "LumyteParleyBrowser", "LumyteParleyNativeToolchain", "LumyteParleyNativePath", "LumyteParleyNativeOutput", "LumyteParleyRustNoticesPath",
        "_DocumentationSvgOutput", "LumyteDocumentationSvgWasmOutput", "LumyteDocumentationSvgWasmPath", "LumyteDocumentationSvgWasmRustNoticesPath",
        "LumyteBuildParleyWasm", "LumyteParleyWasmToolchain", "LumyteParleyWasmPath", "LumyteParleyWasmOutput", "LumyteParleyPythonPath",
        "LumyteBuildUsvgNative", "LumyteUsvgNativePath", "LumyteUsvgNativeOutput", "LumyteBuildWgpuNative", "LumyteWgpuNativePath", "LumyteWgpuNativeOutput", "LumyteWgpuNativeProvenance", "LumyteWgpuPython", "LumyteWgpuCargo", "LumyteWgpuRustc",
        "LumyteDirect3D12Output", "LumyteAgilityChannel", "LumyteAgilityPackageVersion", "NuGetPackageRoot", "RestorePackagesPath", "PkgMicrosoft_Direct3D_D3D12", "PkgMicrosoft_Direct3D_WARP", "_LumyteCefSupervisorPath", "EmscriptenSdkToolsPath", "EmscriptenCacheSdkCacheDir", "EmscriptenNodeToolsPath", "NETCoreSdkRuntimeIdentifier", "DesignTimeBuild"
    ];

    /// <summary>Declares evaluated legacy imports with no active native consumer or producer.</summary>
    public IReadOnlyCollection<string> GetInactiveImports(JsonElement evaluation) => LegacyNativeInactiveImports.Get(evaluation);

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
        using Stream metadata = typeof(LegacyNativeAdapter).Assembly.GetManifestResourceStream("Lumyte.Build.PythonRuntimes.json") ?? throw new InvalidOperationException("Pinned Python metadata missing.");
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

    // Call explicitly from selected-project entry preparation, never from ReadAsync.
    public async Task<string?> PrepareAgilityAsync(string project, IReadOnlyDictionary<string, string> effectiveProperties,
        bool noRestore, bool noBuild, CancellationToken token)
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }
        string path = Path.GetFullPath(project, canonicalRoot);
        string relative = Path.GetRelativePath(canonicalRoot, path);
        if (relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) || Path.IsPathRooted(relative))
        {
            throw new ArgumentException("Package preparation requires a canonical repository project.", nameof(project));
        }
        var query = new List<string> { "msbuild", path, "-nologo", "-getProperty:PkgMicrosoft_Direct3D_D3D12,LumyteAgilityPackageVersion,NuGetPackageRoot,RestorePackagesPath" };
        foreach (KeyValuePair<string, string> property in effectiveProperties)
        {
            query.Add("-p:" + property.Key + "=" + property.Value);
        }
        string json = await Execution.ProcessRunner.RunAsync(dotnetExecutable, query, canonicalRoot, token).ConfigureAwait(false);
        using var document = JsonDocument.Parse(json);
        var properties = document.RootElement.GetProperty("Properties").EnumerateObject()
            .ToDictionary(property => property.Name, property => property.Value.GetString() ?? "", StringComparer.OrdinalIgnoreCase);
        bool hasGeneratedPath = properties.TryGetValue("PkgMicrosoft_Direct3D_D3D12", out string? generated) && generated.Length > 0 && Directory.Exists(generated);
        if (!hasGeneratedPath && !noRestore && !noBuild)
        {
            var restore = new List<string> { "restore", path };
            foreach (KeyValuePair<string, string> property in effectiveProperties)
            {
                restore.Add("-p:" + property.Key + "=" + property.Value);
            }
            await Execution.ProcessRunner.RunAsync(dotnetExecutable, restore, canonicalRoot, token).ConfigureAwait(false);
        }
        return await ResolveAgilityPackageRootAsync(properties, token).ConfigureAwait(false);
    }

    private async Task<string> ResolveAgilityPackageRootAsync(IReadOnlyDictionary<string, string> properties, CancellationToken token)
    {
        string Get(string name) => properties.TryGetValue(name, out string? value) ? value : "";
        string explicitRoot = Get("PkgMicrosoft_Direct3D_D3D12");
        if (explicitRoot.Length > 0)
        {
            string selected = Path.GetFullPath(explicitRoot, canonicalRoot);
            if (!Directory.Exists(selected))
            {
                throw new DirectoryNotFoundException("The explicitly selected Agility SDK package is missing: " + selected);
            }
            return selected;
        }
        string version = Get("LumyteAgilityPackageVersion");
        if (version.Length == 0 || version.IndexOfAny(['/', '\\']) >= 0 || version is "." or "..")
        {
            throw new InvalidOperationException("Agility package resolution requires the evaluated LumyteAgilityPackageVersion.");
        }
        string packages = Get("RestorePackagesPath");
        if (packages.Length == 0)
        {
            packages = Get("NuGetPackageRoot");
        }
        if (packages.Length == 0)
        {
            packages = Environment.GetEnvironmentVariable("NUGET_PACKAGES") ?? "";
        }
        if (packages.Length == 0)
        {
            // Ask NuGet to honor repository/user globalPackagesFolder configuration without restoring.
            string output = await Execution.ProcessRunner.RunAsync(dotnetExecutable, ["nuget", "locals", "global-packages", "--list"], canonicalRoot, token).ConfigureAwait(false);
            string line = output.Split('\n').Select(value => value.Trim()).Single(value => value.StartsWith("global-packages:", StringComparison.Ordinal));
            packages = line["global-packages:".Length..].Trim();
        }
        string package = Path.Combine(Path.GetFullPath(packages, canonicalRoot), "microsoft.direct3d.d3d12", version.ToLowerInvariant());
        if (!Directory.Exists(package))
        {
            throw new DirectoryNotFoundException("The selected Agility SDK package is not prepared: " + package + ". Prepare packages explicitly before planning; NoBuild/NoRestore never restore implicitly.");
        }
        return package;
    }

    public async Task<IReadOnlyList<NativeBuildDefinition>> ReadAsync(string root, string project,
        IReadOnlyDictionary<string, string> effectiveprops, JsonElement evaluation, CancellationToken token)
    {
        root = Path.GetFullPath(root);
        var properties = new Dictionary<string, string>(effectiveprops, StringComparer.OrdinalIgnoreCase);
        if (evaluation.TryGetProperty("Properties", out JsonElement evaluated))
        {
            foreach (JsonProperty property in evaluated.EnumerateObject())
            {
                properties[property.Name] = property.Value.GetString() ?? "";
            }
        }

        string Get(string name, string fallback = "") => properties.TryGetValue(name, out string? value) && value.Length > 0 ? value : fallback;
        bool cacheOnly = requirePreparedTools || Get("NoBuild").Equals("true", StringComparison.OrdinalIgnoreCase);
        bool Enabled(string name) => !Get(name).Equals("false", StringComparison.OrdinalIgnoreCase);
        if (Get("DesignTimeBuild").Equals("true", StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        var imports = Get("MSBuildAllProjects").Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => Path.GetFullPath(p, Path.GetDirectoryName(Path.GetFullPath(project, root))!)).ToHashSet(StringComparer.Ordinal);
        bool Imported(string name) => imports.Contains(Path.Combine(root, "build", "Targets", name + ".targets"));
        string host = Get("NETCoreSdkRuntimeIdentifier", System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier);
        string rid = Get("RuntimeIdentifier", host);
        string configuration = Get("Configuration", "Release");
        var result = new List<NativeBuildDefinition>();
        bool browser = rid.Equals("browser-wasm", StringComparison.OrdinalIgnoreCase) || Get("LumyteParleyBrowser").Equals("true", StringComparison.OrdinalIgnoreCase);
        if (Imported("ParleyNative") && !browser && Get("LumyteBuildParleyNative", "true").Equals("true", StringComparison.OrdinalIgnoreCase))
        {
            await Add("parley", "ParleyNative", "native/lumyte_text_parley", Get("LumyteParleyNativeToolchain", "1.99.1"),
                [(Library("lumyte_text_parley"), "LumyteParleyNativePath"), ("RUST-STANDARD-LIBRARY-NOTICES.html", "LumyteParleyRustNoticesPath")], "LumyteParleyNativeOutput");
        }

        const string DocumentationBrowserImport = "samples/Lumyte.Documentation.Runner/Browser.targets";
        bool documentationSvg = imports.Contains(Path.Combine(root, DocumentationBrowserImport));
        if (Get("LumyteNativeCliBackend") == "usvg-wasm" || documentationSvg)
        {
            await Add("usvg-wasm", "", "native/lumyte_svg_usvg", Get("LumyteParleyWasmToolchain", "nightly-2026-10-20"),
                [("lumyte_svg_usvg.a", documentationSvg ? "LumyteDocumentationSvgWasmPath" : ""),
                 ("RUST-STANDARD-LIBRARY-NOTICES.html", documentationSvg ? "LumyteDocumentationSvgWasmRustNoticesPath" : "")],
                documentationSvg ? "LumyteDocumentationSvgWasmOutput" : "", documentationSvg ? DocumentationBrowserImport : null);
        }

        if (Imported("ParleyBrowser") && Enabled("LumyteBuildParleyWasm"))
        {
            await Add("parley-wasm", "ParleyBrowser", "native/lumyte_text_parley", Get("LumyteParleyWasmToolchain", "nightly-2026-10-20"),
                [("liblumyte_text_parley.a", "LumyteParleyWasmPath"), ("RUST-STANDARD-LIBRARY-NOTICES.html", "")], "LumyteParleyWasmOutput");
        }

        if (Imported("UsvgNative") && Enabled("LumyteBuildUsvgNative"))
        {
            await Add("usvg", "UsvgNative", "native/lumyte_svg_usvg", Get("LumyteNativeToolchain", "1.99.1"),
                [(Library("lumyte_svg_usvg"), "LumyteUsvgNativePath"), ("SVG-RUST-STANDARD-LIBRARY-NOTICES.html", "")], "LumyteUsvgNativeOutput");
        }

        if (Imported("WgpuNative") && Enabled("LumyteBuildWgpuNative"))
        {
            await Add("wgpu", "WgpuNative", "native/wgpu_native", "1.99.1",
                [(Library("lumyte_wgpu_native"), "LumyteWgpuNativePath"), ("provenance.json", "LumyteWgpuNativeProvenance"), ("WGPU-THIRD-PARTY-NOTICES.txt", ""), ("RUST-STANDARD-LIBRARY-NOTICES.html", "")], "LumyteWgpuNativeOutput");
        }

        if (Imported("Direct3D12Native") && OperatingSystem.IsWindows())
        {
            await Add("direct3d12", "Direct3D12Native", "native/lumyte_graphics_d3d12", "", [("lumyte_graphics_d3d12.dll", "")], "LumyteDirect3D12Output");
        }

        if (Imported("CefSupervisor") && OperatingSystem.IsLinux())
        {
            await Add("cef-supervisor", "CefSupervisor", "src/UI/Lumyte.UI.WebView.Cef.Supervisor", "1.99.1", [("lumyte-cef-supervisor", "_LumyteCefSupervisorPath")], "");
        }

        return result;

        string[] OriginalOutputs(string backend, (string File, string Property)[] artifacts, string directoryProperty)
        {
            string directory = Get(directoryProperty, backend switch
            {
                "parley" => "artifacts/text-parley/native",
                "parley-wasm" => "artifacts/text-parley/wasm",
                "usvg" => "artifacts/svg-usvg/native",
                "usvg-wasm" => Get("_DocumentationSvgOutput", "artifacts/svg-usvg/wasm"),
                "wgpu" => "artifacts/wgpu-native",
                "cef-supervisor" => "artifacts/cef-supervisor/native",
                _ => "artifacts/direct3d12",
            });
            var paths = new HashSet<string>(StringComparer.Ordinal);
            string? Relative(string path)
            {
                string full = Path.GetFullPath(path, root);
                foreach (string basis in new[] { root, Path.GetFullPath(canonicalRoot) })
                {
                    string relative = Path.GetRelativePath(basis, full).Replace('\\', '/');
                    if (!Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith("../", StringComparison.Ordinal))
                    {
                        return relative;
                    }
                }
                return null;
            }
            foreach ((string File, string Property) artifact in artifacts)
            {
                string path = artifact.Property.Length > 0 ? Get(artifact.Property, Path.Combine(directory, artifact.File)) : Path.Combine(directory, artifact.File);
                if (Relative(path) is { } relative)
                {
                    paths.Add(relative);
                }
            }
            // Use the expanded identity, not Link or a filename-only match. This deliberately
            // excludes static notices/licenses and restored Agility/WARP package inputs.
            if (evaluation.TryGetProperty("Items", out JsonElement items))
            {
                foreach (string type in new[] { "None", "Content", "NativeFileReference" })
                {
                    if (!items.TryGetProperty(type, out JsonElement values))
                    {
                        continue;
                    }
                    foreach (JsonElement item in values.EnumerateArray())
                    {
                        string path = item.TryGetProperty("FullPath", out JsonElement full) ? full.GetString() ?? "" : item.TryGetProperty("Identity", out JsonElement identity) ? identity.GetString() ?? "" : "";
                        if (path.Length > 0 && Relative(Path.GetFullPath(path, Path.GetDirectoryName(Path.GetFullPath(project, root))!)) is { } relative && paths.Contains(relative))
                        {
                            paths.Add(relative);
                        }
                    }
                }
            }
            return paths.Order(StringComparer.Ordinal).ToArray();
        }

        string Library(string stem) => host.StartsWith("win-", StringComparison.Ordinal) ? stem + ".dll" : "lib" + stem + (host.StartsWith("osx-", StringComparison.Ordinal) ? ".dylib" : ".so");
        async Task Add(string backend, string import, string source, string toolchain, (string File, string Property)[] artifacts, string directoryProperty, string? coveredImport = null)
        {
            token.ThrowIfCancellationRequested();
            bool wasm = backend.EndsWith("-wasm", StringComparison.Ordinal);
            if (!wasm && rid != host)
            {
                throw new InvalidOperationException($"{backend} source builds require SDK host {host}, not {rid}.");
            }

            if (backend == "usvg" && browser)
            {
                throw new InvalidOperationException("Static SVG currently supports native desktop only.");
            }

            var arguments = new List<string> { "--target", "Native", "--native-backend", backend, "--native-uncached", "true", "--root", "{invocation}", "--repository-root", "{root}", "--configuration", configuration, "--output", "{output}" };
            var inputs = new List<NativeInput>();
            var toolInputs = new List<string>();
            void Tool(string path) { if (!File.Exists(path) && !Directory.Exists(path)) { throw new FileNotFoundException("Native tool input is missing: " + path); } toolInputs.Add(Path.GetFullPath(path)); }
            var environment = new Dictionary<string, string?>();
            var consumerProperties = new Dictionary<string, string>
            {
                ["LumyteNativeAdapterPrepared_" + backend.Replace('-', '_')] = "true",
            };
            void Input(string path, bool required = true)
            {
                path = Path.GetFullPath(path, root);
                string[] files = Directory.Exists(path) ? Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)
                    .Where(f => !Path.GetRelativePath(path, f).Split(Path.DirectorySeparatorChar).Any(p => p is "target" or "obj" or "bin" or ".git" or "__pycache__" or ".pytest_cache" or ".mypy_cache" or ".ruff_cache")
                        && !Path.GetExtension(f).Equals(".pyc", StringComparison.OrdinalIgnoreCase)
                        && !Path.GetExtension(f).Equals(".pyo", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal).ToArray() : File.Exists(path) ? [path] : [];
                if (required && files.Length == 0)
                {
                    throw new FileNotFoundException("Required native adapter input is missing: " + path);
                }

                inputs.Add(new NativeInput("legacy:" + backend, path, required, files));
            }
            Input(source); Input("native"); Input("build"); Input("modules/build/src");
            Input(".cargo", required: false); Input("Cargo.toml", required: false); Input("Cargo.lock", required: false);
            Input("Directory.Packages.props"); Input("global.json");
            if (toolchain.Length > 0) { arguments.AddRange(["--toolchain", toolchain]); }
            if (backend is "wgpu" or "parley" or "parley-wasm" or "usvg-wasm" && (Get("LumyteWgpuCargo").Length > 0 || Get("LumyteWgpuRustc").Length > 0))
            {
                string cargo = Get("LumyteWgpuCargo"), rustc = Get("LumyteWgpuRustc");
                if (cargo.Length == 0 || rustc.Length == 0)
                {
                    throw new ArgumentException("Supply both LumyteWgpuCargo and LumyteWgpuRustc.");
                }

                Tool(cargo); Tool(rustc);
                string sysroot = cacheOnly ? PreparedSysroot(rustc, toolchain, wasm) : (await ProcessRunner.RunAsync(rustc, ["--print", "sysroot"], root, captureOutput: true).ConfigureAwait(false)).Trim();
                Tool(sysroot); arguments.AddRange(["--cargo", cargo, "--rustc", rustc]);
            }
            else if (toolchain.Length > 0)
            {
                (RustToolchain Toolchain, string Sysroot)? prepared = cacheOnly ? ResolvePreparedRust(toolchain, wasm) : null;
                RustToolchain rust = prepared?.Toolchain ?? await RustToolchain.ResolveAsync(canonicalRoot, toolchain, wasm).ConfigureAwait(false);
                foreach (KeyValuePair<string, string> pair in rust.EnvironmentOverrides)
                {
                    environment[pair.Key] = pair.Value;
                }
                // Hash the selected sysroot, not ambient rustc: compiler, standard libraries,
                // legal notices and (for browser) rust-src all affect the durable outputs.
                string sysroot = prepared?.Sysroot ?? (await ProcessRunner.RunAsync(rust.RustcPath, [$"+{rust.Toolchain}", "--print", "sysroot"], root, environment, captureOutput: true).ConfigureAwait(false)).Trim();
                Tool(sysroot); Tool(rust.CargoPath); Tool(rust.RustcPath);
                if (backend is "parley" or "parley-wasm" or "usvg-wasm" or "wgpu")
                {
                    arguments.AddRange(["--cargo", rust.CargoPath, "--rustc", rust.RustcPath]);
                }
            }
            if (backend == "wgpu" || wasm)
            {
                string sdk = Get("EmscriptenSdkToolsPath");
                string? explicitPython = Get(wasm ? "LumyteParleyPythonPath" : "LumyteWgpuPython") is { Length: > 0 } selectedPython ? selectedPython : null;
                string python = cacheOnly ? ResolvePreparedPython(wasm ? sdk : null, explicitPython) : await PythonRuntime.ResolveAsync(canonicalRoot, wasm ? sdk : null, explicitPython).ConfigureAwait(false);
                arguments.AddRange(["--python", python]); Tool(Path.GetDirectoryName(python)!);
                if (backend == "wgpu")
                {
                    // Validation uses this same identity-bound interpreter. Do not re-enter Setup
                    // after the native producer has already prepared and verified its toolchain.
                    consumerProperties["LumyteWgpuPython"] = python;
                }
                if (wasm)
                {
                    consumerProperties["LumyteParleyPythonPath"] = python;
                    string cache = Get("EmscriptenCacheSdkCacheDir");
                    string node = Path.Combine(Get("EmscriptenNodeToolsPath"), "bin", OperatingSystem.IsWindows() ? "node.exe" : "node");
                    if (sdk.Length == 0 || cache.Length == 0)
                    {
                        throw new InvalidOperationException("Browser adapter requires evaluated Emscripten SDK and cache paths.");
                    }

                    Tool(sdk); Tool(cache); Tool(node);
                    arguments.AddRange(["--emsdk", sdk, "--cache", cache, "--node", node]);
                }
            }
            if (backend == "direct3d12")
            {
                string agility = await ResolveAgilityPackageRootAsync(properties, token).ConfigureAwait(false);
                Tool(agility);
                arguments.AddRange(["--agility-sdk-root", agility, "--agility-channel", Get("LumyteAgilityChannel", "Stable")]);
            }
            var nativeProperties = new Dictionary<string, string>();
            foreach ((string File, string Property) artifact in artifacts)
            {
                if (artifact.Property.Length > 0)
                {
                    nativeProperties[artifact.Property] = artifact.File;
                }
            }

            if (directoryProperty.Length > 0)
            {
                nativeProperties[directoryProperty] = ".";
            }

            string runner = typeof(LegacyNativeAdapter).Assembly.Location;
            string dotnet = Path.GetFullPath(dotnetExecutable);
            Tool(Path.GetDirectoryName(runner)!); Tool(dotnet);
            arguments.AddRange(["--native-tool-environment", JsonSerializer.Serialize(environment)]);
            arguments.Insert(0, runner);
            var options = new Dictionary<string, string>
            {
                ["Executable"] = dotnet,
                ["ToolInputs"] = JsonSerializer.Serialize(toolInputs),
                ["ToolVersions"] = JsonSerializer.Serialize(new Dictionary<string, string> { ["Rust"] = toolchain }),
                ["Arguments"] = JsonSerializer.Serialize(arguments),
                ["ConstantProperties"] = JsonSerializer.Serialize(consumerProperties),
                ["CoveredImports"] = JsonSerializer.Serialize(coveredImport is not null ? [coveredImport] : import.Length == 0 ? Array.Empty<string>() : ["build/Targets/" + import + ".targets"]),
                ["OriginalOutputs"] = JsonSerializer.Serialize(OriginalOutputs(backend, artifacts, directoryProperty)),
                ["NativeProperties"] = JsonSerializer.Serialize(nativeProperties),
                ["OutputFiles"] = JsonSerializer.Serialize(artifacts.ToDictionary(a => a.File, a => a.File)),
            };
            foreach (string tool in backend == "direct3d12" ? new[] { "cmake", "ninja", "cl" } : new[] { "cc", "ar" })
            {
                string filename = tool + (OperatingSystem.IsWindows() ? ".exe" : "");
                string? path = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator).Select(p => Path.Combine(p, filename)).FirstOrDefault(File.Exists);
                if (path is not null)
                {
                    Tool(path);
                }
            }
            foreach (string name in new[] { "LIBCLANG_PATH", "SDKROOT", "WindowsSdkDir", "VCToolsInstallDir" })
            {
                string? path = Environment.GetEnvironmentVariable(name);
                if (!string.IsNullOrEmpty(path))
                {
                    Tool(path);
                }
            }
            options["ToolInputs"] = JsonSerializer.Serialize(toolInputs);
            string[] envNames = ["PATH", "CC", "CXX", "AR", "CFLAGS", "CXXFLAGS", "LDFLAGS", "RUSTFLAGS", "CARGO_ENCODED_RUSTFLAGS", "CARGO_HOME", "RUSTUP_HOME", "LIBCLANG_PATH", "BINDGEN_EXTRA_CLANG_ARGS", "SDKROOT", "MACOSX_DEPLOYMENT_TARGET", "INCLUDE", "LIB", "LIBPATH", "WindowsSdkDir", "VCToolsInstallDir"];
            NativeEnvironment[] env = envNames.Select(name => { string? value = Environment.GetEnvironmentVariable(name); return new NativeEnvironment(name, value is not null, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value ?? ""))).ToLowerInvariant()); }).ToArray();
            NativeOutput[] outputs = artifacts.Select(a => new NativeOutput(a.File, "Artifact", wasm && a.File.EndsWith(".a", StringComparison.Ordinal) ? ["Link"] : backend == "usvg-wasm" ? ["Publish"] : ["Runtime", "Publish"], true,
                backend == "wgpu" && a.File.EndsWith("NOTICES.txt", StringComparison.Ordinal) || backend == "wgpu" && a.File.EndsWith("NOTICES.html", StringComparison.Ordinal) ? "licenses/wgpu-native/" + a.File : backend == "usvg-wasm" && a.File.EndsWith(".html", StringComparison.Ordinal) ? "wwwroot/SVG-RUST-STANDARD-LIBRARY-NOTICES.html" : wasm ? "wwwroot/" + a.File : a.File)).ToArray();
            result.Add(new NativeBuildDefinition("legacy:" + backend, "Command", root, Path.GetFullPath(project, root), Path.Combine(root, source), configuration, wasm ? "browser-wasm" : host, options, inputs, env, outputs));
        }
    }
}
