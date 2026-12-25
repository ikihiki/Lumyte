using System.Diagnostics;
using System.Text.Json;

namespace Lumyte.Build;

/// <summary>Collects selected distribution tools without hashing an SDK installation or system prefix.</summary>
internal static class DistributionToolchain
{
    internal static readonly string[] PropertyNames =
    [
        "MSBuildToolsPath", "MSBuildSDKsPath", "MicrosoftNETBuildTasksAssembly", "ProjectAssetsFile", "PublishAot", "RuntimeIdentifier", "TargetFramework",
        "IlcToolsPath", "ILCompilerPackagePath", "IlcSdkPath", "EmscriptenSdkToolsPath", "EmscriptenNodeToolsPath",
        "EmscriptenLLVMToolsPath", "EmscriptenBinaryenToolsPath", "EmscriptenUpstreamBinPath", "ClangExecutable", "CppCompilerAndLinker", "CppCompilerAndLinkerAlternative", "CppLinker",
        "NativeCompiler", "NativeLinker", "LinkerName", "WindowsSdkDir", "WindowsSDKVersion", "VCToolsInstallDir", "WasmNativeStrip", "WasmClang", "WasmLd", "WasmOpt", "NodeExecutable",
        "LumyteDistributionToolInputs"
    ];
    internal static readonly string[] EnvironmentNames =
    [
        "PATH", "CC", "CXX", "CFLAGS", "CXXFLAGS", "CPPFLAGS", "LDFLAGS", "SDKROOT", "LD_LIBRARY_PATH",
        "EM_CONFIG", "EM_CACHE", "EMCC_CFLAGS", "DOTNET_EMSCRIPTEN_LLVM_ROOT", "DOTNET_EMSCRIPTEN_BINARYEN_ROOT",
        "DOTNET_EMSCRIPTEN_NODE_JS", "DOTNET_ROOT", "DOTNET_STARTUP_HOOKS", "LUMYTE_CI_IMAGE", "ImageOS", "ImageVersion",
        "INCLUDE", "LIB", "LIBPATH", "WindowsSdkDir", "WindowsSDKVersion", "VCToolsInstallDir", "MACOSX_DEPLOYMENT_TARGET", "DYLD_LIBRARY_PATH"
    ];
    internal static IReadOnlyList<string> ActiveEnvironmentNames => EnvironmentNames.Concat(Environment.GetEnvironmentVariables().Keys.Cast<string>()
        .Where(name => name.StartsWith("DOTNET_EMSCRIPTEN_", StringComparison.Ordinal))).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
    internal sealed record Inputs(IReadOnlyList<string> Files, IReadOnlyList<string> Directories);

    internal static async Task<Inputs> CaptureAsync(string repositoryRoot, string dotnetExecutable,
        IReadOnlyDictionary<string, string> properties, IEnumerable<string> activeImports,
        IEnumerable<string> assetsFiles, CancellationToken token = default)
    {
        string root = Path.GetFullPath(repositoryRoot);
        var files = new HashSet<string>(StringComparer.Ordinal);
        var trees = new HashSet<string>(StringComparer.Ordinal);
        var tools = new HashSet<string>(StringComparer.Ordinal);
        bool hasIlCompiler = false, hasEmscripten = false;
        string Get(string name) => properties.TryGetValue(name, out string? value) ? value : "";
        string Full(string path) => Path.GetFullPath(path, root);
        void FileInput(string path)
        {
            path = Full(path);
            if (!File.Exists(path)) { throw new FileNotFoundException("Selected distribution input is missing.", path); }
            files.Add(path);
            if (new FileInfo(path).LinkTarget is not null)
            {
                files.Add(new FileInfo(path).ResolveLinkTarget(true)?.FullName ?? throw new IOException("Broken tool link: " + path));
            }
        }
        void Tree(string path)
        {
            path = Full(path);
            RejectBroadDirectory(path, dotnetExecutable);
            if (!Directory.Exists(path)) { throw new DirectoryNotFoundException("Selected distribution tool directory is missing: " + path); }
            CollectStableTrees(path, files, trees, new HashSet<string>(StringComparer.Ordinal), token);
        }
        string SelectedTool(string value, string? property)
        {
            if (Path.IsPathRooted(value) || value.Contains('/') || value.Contains('\\')) { return ResolveExecutable(value, root); }
            string sdkTools = Get("EmscriptenSdkToolsPath");
            var candidates = new List<string>();
            void At(string directory, string relative)
            {
                if (directory.Length > 0) { candidates.Add(Path.Combine(Full(directory), relative)); }
            }
            string executable = value + (OperatingSystem.IsWindows() && Path.GetExtension(value).Length == 0 ? ".exe" : "");
            if (value is "emcc" or "em++" or "emar" or "emranlib")
            {
                At(sdkTools, "emscripten/" + value + ".py");
                At(sdkTools, "emscripten/" + value + (OperatingSystem.IsWindows() ? ".bat" : ""));
            }
            else if (value is "clang" or "clang++" or "wasm-ld" or "llvm-ar" or "llvm-strip" or "llvm-objcopy")
            {
                At(Get("EmscriptenLLVMToolsPath"), executable);
                At(Get("EmscriptenUpstreamBinPath"), executable);
                At(sdkTools, "bin/" + executable);
            }
            else if (value == "wasm-opt")
            {
                At(Get("EmscriptenBinaryenToolsPath"), executable);
                At(Get("EmscriptenBinaryenToolsPath"), "bin/" + executable);
                At(sdkTools, executable);
                At(sdkTools, "bin/" + executable);
            }
            else if (value == "node")
            {
                At(Get("EmscriptenNodeToolsPath"), "bin/" + executable);
                At(Get("EmscriptenNodeToolsPath"), executable);
            }
            if (candidates.Count > 0)
            {
                return candidates.FirstOrDefault(System.IO.File.Exists) ?? throw new FileNotFoundException("Logical distribution tool is missing from the selected SDK payload.", value);
            }
            try { return ResolveExecutable(value, root); }
            catch (FileNotFoundException) when (property is "CppCompilerAndLinker" or "CppLinker" or "ClangExecutable" && value == Get("CppCompilerAndLinker") && Get("CppCompilerAndLinkerAlternative").Length > 0)
            {
                // Mirror the SDK's explicit _WhereLinker/_WhereLinkerAlt selection, not a provider substitution.
                return ResolveExecutable(Get("CppCompilerAndLinkerAlternative"), root);
            }
        }
        string Tool(string value, string? property = null)
        {
            string path = SelectedTool(value, property);
            FileInput(path);
            tools.Add(new FileInfo(path).ResolveLinkTarget(true)?.FullName ?? path);
            return path;
        }
        Tool(dotnetExecutable);
        foreach (string import in activeImports)
        {
            string path = Full(import);
            FileInput(path);
            string? pack = SelectedPack(path);
            if (pack is not null) { Tree(pack); hasEmscripten |= pack.Contains("Emscripten", StringComparison.OrdinalIgnoreCase); }
        }
        foreach (string name in new[] { "IlcToolsPath", "ILCompilerPackagePath", "IlcSdkPath", "EmscriptenSdkToolsPath", "EmscriptenNodeToolsPath", "EmscriptenLLVMToolsPath", "EmscriptenBinaryenToolsPath", "EmscriptenUpstreamBinPath" })
        {
            string value = Get(name);
            if (value.Length > 0)
            {
                Tree(value);
                hasIlCompiler |= name is "IlcToolsPath" or "ILCompilerPackagePath" or "IlcSdkPath";
                hasEmscripten |= name.StartsWith("Emscripten", StringComparison.Ordinal) && name != "EmscriptenNodeToolsPath";
            }
        }
        foreach (string name in new[] { "ClangExecutable", "CppCompilerAndLinker", "CppLinker", "NativeCompiler", "NativeLinker", "WasmClang", "WasmLd", "WasmOpt", "NodeExecutable" })
        {
            string value = Get(name);
            if (value.Length > 0) { Tool(value, name); }
        }
        // Include selected SDK task payloads, not the dotnet root or all installed SDKs.
        string sdk = Get("MSBuildToolsPath");
        if (sdk.Length > 0)
        {
            foreach (string relative in new[] { "MSBuild.dll", "MSBuild.deps.json", "MSBuild.runtimeconfig.json" })
            {
                string path = Path.Combine(Full(sdk), relative);
                if (File.Exists(path)) { FileInput(path); }
            }
        }
        string taskAssembly = Get("MicrosoftNETBuildTasksAssembly");
        string sdks = Get("MSBuildSDKsPath");
        if (taskAssembly.Length > 0)
        {
            FileInput(taskAssembly);
            Tree(Path.GetDirectoryName(Full(taskAssembly))!);
        }
        else if (sdks.Length > 0)
        {
            string tasks = Path.Combine(Full(sdks), "Microsoft.NET.Sdk", "tools");
            if (Directory.Exists(tasks)) { Tree(tasks); }
        }
        foreach (string asset in assetsFiles.Append(Get("ProjectAssetsFile")).Where(path => path.Length > 0).Select(Full).Distinct(StringComparer.Ordinal))
        {
            FileInput(asset);
            using var document = JsonDocument.Parse(await System.IO.File.ReadAllTextAsync(asset, token).ConfigureAwait(false));
            JsonElement data = document.RootElement;
            if (!data.TryGetProperty("libraries", out JsonElement libraries) || !data.TryGetProperty("packageFolders", out JsonElement folders)) { continue; }
            foreach (JsonProperty library in libraries.EnumerateObject())
            {
                string id = library.Name.Split('/')[0];
                if (!id.Contains("ilcompiler", StringComparison.OrdinalIgnoreCase) && !id.Contains("emscripten", StringComparison.OrdinalIgnoreCase) && !id.StartsWith("Microsoft.NET.Runtime.WebAssembly", StringComparison.OrdinalIgnoreCase)) { continue; }
                string relative = library.Value.TryGetProperty("path", out JsonElement packagePath) ? packagePath.GetString()! : library.Name.ToLowerInvariant();
                string? package = folders.EnumerateObject().Select(folder => Path.Combine(folder.Name, relative)).FirstOrDefault(Directory.Exists);
                if (package is null) { throw new DirectoryNotFoundException("Selected distribution package is not restored: " + library.Name); }
                Tree(package);
                hasIlCompiler |= id.Contains("ilcompiler", StringComparison.OrdinalIgnoreCase);
                hasEmscripten |= id.Contains("emscripten", StringComparison.OrdinalIgnoreCase);
            }
        }
        foreach (string declared in Get("LumyteDistributionToolInputs").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (Directory.Exists(Full(declared))) { Tree(declared); } else { FileInput(declared); }
        }
        foreach (string name in new[] { "EM_CONFIG", "DOTNET_EMSCRIPTEN_NODE_JS" })
        {
            string? value = Environment.GetEnvironmentVariable(name);
            if (!string.IsNullOrWhiteSpace(value)) { FileInput(value); }
        }
        foreach (string name in new[] { "DOTNET_EMSCRIPTEN_LLVM_ROOT", "DOTNET_EMSCRIPTEN_BINARYEN_ROOT", "SDKROOT", "VCToolsInstallDir" })
        {
            string? value = Environment.GetEnvironmentVariable(name);
            if (!string.IsNullOrWhiteSpace(value)) { Tree(value); }
        }
        foreach (string hook in (Environment.GetEnvironmentVariable("DOTNET_STARTUP_HOOKS") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)) { FileInput(hook); }
        string windowsSdk = Get("WindowsSdkDir");
        if (windowsSdk.Length == 0) { windowsSdk = Environment.GetEnvironmentVariable("WindowsSdkDir") ?? ""; }
        if (windowsSdk.Length > 0)
        {
            string version = Get("WindowsSDKVersion");
            if (version.Length == 0) { version = Environment.GetEnvironmentVariable("WindowsSDKVersion") ?? ""; }
            version = version.TrimEnd('/', '\\');
            if (version.Length == 0 || version.IndexOfAny(['/', '\\']) >= 0) { throw new InvalidDataException("The selected Windows SDK version is required; do not fingerprint the whole Windows Kits parent."); }
            foreach (string payload in new[] { "Include", "Lib", "bin" })
            {
                string path = Path.Combine(windowsSdk, payload, version);
                if (Directory.Exists(path)) { Tree(path); }
                else if (payload is "Include" or "Lib") { throw new DirectoryNotFoundException("Selected Windows SDK payload missing: " + path); }
            }
        }
        // The running SDK host uses this one selected shared runtime, not every installed runtime.
        string runtimeRoot = System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory();
        string hostRoot = Path.GetDirectoryName(new FileInfo(Full(dotnetExecutable)).ResolveLinkTarget(true)?.FullName ?? Full(dotnetExecutable))!;
        if (runtimeRoot.StartsWith(hostRoot + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            Tree(runtimeRoot);
            string runtimeVersion = Path.GetFileName(Path.TrimEndingDirectorySeparator(runtimeRoot));
            string fxr = Path.Combine(hostRoot, "host", "fxr", runtimeVersion);
            if (Directory.Exists(fxr)) { Tree(fxr); }
        }
        bool aot = Get("PublishAot").Equals("true", StringComparison.OrdinalIgnoreCase);
        if (aot)
        {
            if (!hasIlCompiler && Get("LumyteDistributionToolInputs").Length == 0) { throw new InvalidDataException("AOT distribution compiler payload was not resolved; expose IlcToolsPath/ILCompilerPackagePath or declare LumyteDistributionToolInputs."); }
            string compiler = Get("CppCompilerAndLinker");
            if (compiler.Length == 0) { compiler = Get("ClangExecutable"); }
            if (compiler.Length == 0) { compiler = Environment.GetEnvironmentVariable("CC") ?? (OperatingSystem.IsWindows() ? "link.exe" : "clang"); }
            string selectedCompiler = Tool(compiler, "CppCompilerAndLinker");
            foreach (string name in new[] { "CC", "CXX" })
            {
                string? selected = Environment.GetEnvironmentVariable(name);
                if (!string.IsNullOrWhiteSpace(selected)) { Tool(selected); }
            }
            if (!OperatingSystem.IsWindows())
            {
                string selected = selectedCompiler;
                string actualCompiler = new FileInfo(selected).ResolveLinkTarget(true)?.FullName ?? selected;
                bool clang = Path.GetFileName(actualCompiler).Contains("clang", StringComparison.OrdinalIgnoreCase);
                string resource = (await RunAsync(selected, [clang ? "-print-resource-dir" : "-print-file-name=include"], root, token).ConfigureAwait(false)).Trim();
                if (resource.Length > 0 && Directory.Exists(resource)) { Tree(resource); }
                foreach (string library in new[] { "crtbeginS.o", "crtendS.o", "crti.o", "crtn.o", "libgcc.a", "libgcc_s.so", "libc.so", "libstdc++.so" })
                {
                    string selectedFile = (await RunAsync(selected, ["-print-file-name=" + library], root, token).ConfigureAwait(false)).Trim();
                    if (Path.IsPathRooted(selectedFile) && File.Exists(selectedFile)) { FileInput(selectedFile); }
                }
                string linker = Get("LinkerName");
                if (linker.Length > 0)
                {
                    linker = LinkerExecutable(linker);
                }
                else
                {
                    linker = (await RunAsync(selected, ["-print-prog-name=ld"], root, token).ConfigureAwait(false)).Trim();
                }
                if (linker.Length == 0) { throw new InvalidOperationException("The selected compiler did not identify its linker; declare LumyteDistributionToolInputs."); }
                Tool(linker);
                foreach (System.Text.RegularExpressions.Match flag in System.Text.RegularExpressions.Regex.Matches(Environment.GetEnvironmentVariable("LDFLAGS") ?? "", "-fuse-ld=(?:\"([^\"]+)\"|([^\\s]+))"))
                {
                    Tool(LinkerExecutable(flag.Groups[1].Success ? flag.Groups[1].Value : flag.Groups[2].Value));
                }
            }
        }
        if (Get("RuntimeIdentifier") == "browser-wasm" && !hasEmscripten && Get("LumyteDistributionToolInputs").Length == 0)
        {
            throw new InvalidDataException("Browser distribution Emscripten payload was not resolved; expose EmscriptenSdkToolsPath or declare LumyteDistributionToolInputs.");
        }
        var nativeNames = new HashSet<string>(["clang", "clang++", "ld", "ld.lld", "lld", "wasm-ld", "wasm-opt", "llvm-strip", "llvm-ar", "node", "ilc", "python", "python3", "python3.12"], StringComparer.OrdinalIgnoreCase);
        int payloadFiles = 0;
        foreach (string directory in trees)
        {
            foreach (string path in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            {
                if (++payloadFiles > 200000) { throw new InvalidDataException("Selected distribution payload closure exceeds its bound; declare a smaller LumyteDistributionToolInputs closure."); }
                string name = Path.GetFileName(path);
                if (OperatingSystem.IsWindows()) { name = Path.GetFileNameWithoutExtension(name); }
                if (nativeNames.Contains(name)) { Tool(path); }
            }
        }
        // Bounded native dependency discovery: the executable plus loader-selected libraries,
        // never recursive /usr, the parent SDK, or the whole machine's linker search path.
        foreach (string tool in tools.ToArray())
        {
            foreach (string sibling in Directory.EnumerateFiles(Path.GetDirectoryName(tool)!).Where(path => Path.GetExtension(path).Equals(".dll", StringComparison.OrdinalIgnoreCase) || path.Contains(".so", StringComparison.Ordinal) || path.EndsWith(".dylib", StringComparison.Ordinal))) { FileInput(sibling); }
            byte[] magic = new byte[4];
            using (FileStream stream = System.IO.File.OpenRead(tool)) { _ = stream.Read(magic); }
            if (OperatingSystem.IsLinux() && magic.SequenceEqual(new byte[] { 0x7f, 0x45, 0x4c, 0x46 }))
            {
                string dependencies = await RunAsync(ResolveExecutable("ldd", root), [tool], root, token).ConfigureAwait(false);
                foreach (string line in dependencies.Split('\n'))
                {
                    if (line.Contains("not found", StringComparison.Ordinal)) { throw new FileNotFoundException("A selected distribution tool has an unresolved native dependency."); }
                    string value = line.Contains("=>", StringComparison.Ordinal) ? line[(line.IndexOf("=>", StringComparison.Ordinal) + 2)..].Trim() : line.Trim();
                    string path = value.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
                    if (Path.IsPathRooted(path)) { FileInput(path); }
                }
            }
            else if (OperatingSystem.IsMacOS() && (magic.SequenceEqual(new byte[] { 0xcf, 0xfa, 0xed, 0xfe }) || magic.SequenceEqual(new byte[] { 0xca, 0xfe, 0xba, 0xbe })))
            {
                string dependencies = await RunAsync(ResolveExecutable("otool", root), ["-L", tool], root, token).ConfigureAwait(false);
                foreach (string line in dependencies.Split('\n').Skip(1))
                {
                    string path = line.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
                    if (Path.IsPathRooted(path)) { FileInput(path); }
                    else if (path.StartsWith("@", StringComparison.Ordinal)) { throw new NotSupportedException("Declare the resolved @rpath distribution dependency through LumyteDistributionToolInputs: " + path); }
                }
            }
        }
        return new(files.Order(StringComparer.Ordinal).ToArray(), trees.Order(StringComparer.Ordinal).ToArray());
    }

    private static string LinkerExecutable(string name) => name switch
    {
        "lld" => "ld.lld",
        "bfd" => "ld.bfd",
        "gold" => "ld.gold",
        _ => name,
    };

    private static string? SelectedPack(string path)
    {
        string normalized = path.Replace('\\', '/');
        int packs = normalized.IndexOf("/packs/", StringComparison.OrdinalIgnoreCase);
        if (packs < 0) { return null; }
        string[] parts = normalized[(packs + 7)..].Split('/');
        return parts.Length >= 3 ? normalized[..(packs + 7)] + parts[0] + "/" + parts[1] : null;
    }

    private static bool Mutable(string name) => name is "cache" or ".cache" or "__pycache__" or "tmp" or "temp" or ".git";
    private static void CollectStableTrees(string directory, HashSet<string> files, HashSet<string> trees, HashSet<string> visited, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string resolved = new DirectoryInfo(directory).ResolveLinkTarget(true)?.FullName ?? directory;
        if (!visited.Add(resolved)) { return; }
        string[] children = Directory.GetDirectories(resolved);
        bool hasMutable = children.Any(path => Mutable(Path.GetFileName(path))) || children.Any(ContainsMutable) || Directory.GetFiles(resolved).Any(path => Path.GetExtension(path).Equals(".pyc", StringComparison.OrdinalIgnoreCase) || Path.GetExtension(path).Equals(".pyo", StringComparison.OrdinalIgnoreCase));
        if (!hasMutable && new DirectoryInfo(directory).LinkTarget is null && !Directory.EnumerateDirectories(resolved, "*", SearchOption.AllDirectories).Any(path => new DirectoryInfo(path).LinkTarget is not null))
        {
            trees.Add(resolved);
            return;
        }
        foreach (string file in Directory.GetFiles(resolved).Where(path => Path.GetExtension(path) is not ".pyc" and not ".pyo")) { files.Add(file); }
        foreach (string child in children.Where(path => !Mutable(Path.GetFileName(path)))) { CollectStableTrees(child, files, trees, visited, token); }
    }
    private static bool ContainsMutable(string directory)
    {
        if (new DirectoryInfo(directory).LinkTarget is not null) { return true; }
        return Directory.GetDirectories(directory).Any(path => Mutable(Path.GetFileName(path)) || ContainsMutable(path));
    }
    private static void RejectBroadDirectory(string path, string dotnet)
    {
        string normalized = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        string dotnetRoot = Path.GetDirectoryName(Path.GetFullPath(dotnet))!;
        if (normalized == Path.GetPathRoot(normalized) || normalized == dotnetRoot || Path.GetFileName(normalized) is "sdk" or "packs" || Path.GetFileName(Path.GetDirectoryName(normalized)) == "sdk" || new[] { "/usr", "/usr/local", "/usr/bin", "/usr/lib", "/usr/local/bin", "/usr/local/lib", "/bin", "/lib", "/lib64", "/opt" }.Contains(normalized, StringComparer.Ordinal))
        { throw new InvalidDataException("Distribution tool inputs must select bounded payloads, not an SDK/system parent: " + path); }
    }
    private static string ResolveExecutable(string value, string root)
    {
        if (value.Length == 0) { throw new InvalidDataException("Selected distribution tool is empty."); }
        string local = Path.GetFullPath(value, root);
        if (File.Exists(local)) { return local; }
        if (Path.IsPathRooted(value) || value.Contains(Path.DirectorySeparatorChar)) { throw new FileNotFoundException("Selected distribution tool is missing.", value); }
        foreach (string directory in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            string path = Path.Combine(directory, value + (OperatingSystem.IsWindows() && Path.GetExtension(value).Length == 0 ? ".exe" : ""));
            if (File.Exists(path)) { return Path.GetFullPath(path); }
        }
        throw new FileNotFoundException("Selected distribution tool is not an executable path or PATH entry; declare complex wrappers explicitly.", value);
    }
    private static async Task<string> RunAsync(string executable, IEnumerable<string> arguments, string root, CancellationToken token)
    {
        var start = new ProcessStartInfo(executable) { WorkingDirectory = root, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string argument in arguments) { start.ArgumentList.Add(argument); }
        using var process = new Process { StartInfo = start };
        process.Start();
        Task<string> stdout = process.StandardOutput.ReadToEndAsync(token), stderr = process.StandardError.ReadToEndAsync(token);
        try { await process.WaitForExitAsync(token).ConfigureAwait(false); }
        catch (OperationCanceledException) { if (!process.HasExited) { process.Kill(true); } await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false); throw; }
        await Task.WhenAll(stdout, stderr).ConfigureAwait(false);
        if (process.ExitCode != 0)
        {
            string diagnostic = (await stdout.ConfigureAwait(false)) + (await stderr.ConfigureAwait(false));
            if (Path.GetFileName(executable) == "ldd" && (diagnostic.Contains("not a dynamic executable", StringComparison.Ordinal) || diagnostic.Contains("statically linked", StringComparison.Ordinal))) { return ""; }
            throw new InvalidOperationException("Distribution tool dependency probe failed: " + Path.GetFileName(executable));
        }
        return await stdout.ConfigureAwait(false);
    }
}
