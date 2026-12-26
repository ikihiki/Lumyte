using System.Text.Json;
using System.Text.RegularExpressions;

namespace Lumyte.Build.Native;

/// <summary>Validates evaluated Cargo, CMake, Python, input, environment, and output declarations.</summary>
public static class NativeDeclarationReader
{
    /// <summary>The pinned Rust toolchain used unless a definition explicitly selects another version.</summary>
    public const string DefaultRustToolchain = "1.99.1";
    /// <summary>Performs read for the build operation.</summary>
    /// <param name="repositoryRoot">The repository root used to resolve and validate paths.</param>
    /// <param name="projectPath">The project path used by this operation.</param>
    /// <param name="configuration">The configuration used by this operation.</param>
    /// <param name="runtimeIdentifier">The runtime identifier used by this operation.</param>
    /// <param name="evaluatedItems">The evaluated items used by this operation.</param>
    /// <param name="hasLinkConsumer">The has link consumer used by this operation.</param>
    public static IReadOnlyList<NativeBuildDefinition> Read(string repositoryRoot, string projectPath, string configuration,
            string? runtimeIdentifier, IEnumerable<EvaluatedNativeItem> evaluatedItems, bool hasLinkConsumer = false)
    {
        string root = Path.GetFullPath(repositoryRoot);
        string project = NativePaths.Resolve(root, root, projectPath);
        string basis = Path.GetDirectoryName(project)!;
        string[] nativeTypes = new[] { "LumyteCargoBuild", "LumyteCMakeBuild", "LumytePythonBuild", "LumyteNativeInput", "LumyteNativeEnvironment", "LumyteNativeOutput" };
        EvaluatedNativeItem[] items = evaluatedItems.Where(i => nativeTypes.Contains(i.ItemType)).ToArray();
        foreach (EvaluatedNativeItem? evaluated in items)
        {
            SemanticMetadata(evaluated);
        }

        string Get(EvaluatedNativeItem i, string key, string fallback = "") => SemanticMetadata(i).TryGetValue(key, out string? v) && v.Length > 0 ? v : fallback;
        bool Required(EvaluatedNativeItem i) => bool.Parse(Get(i, "Required", "true"));
        EvaluatedNativeItem[] builds = items.Where(i => i.ItemType is "LumyteCargoBuild" or "LumyteCMakeBuild" or "LumytePythonBuild").ToArray();
        string[] ids = builds.Select(i => Get(i, "Id", i.ItemType + ":" + Path.GetRelativePath(root, NativePaths.Resolve(root, basis, i.Include)))).ToArray();
        if (ids.Distinct(StringComparer.Ordinal).Count() != ids.Length)
        {
            throw new InvalidOperationException("Duplicate native build Id.");
        }

        foreach (EvaluatedNativeItem? item in items.Except(builds))
        {
            if (!ids.Contains(Get(item, "Build"), StringComparer.Ordinal))
            {
                throw new InvalidOperationException("Unknown native Build reference.");
            }
        }

        var result = new List<NativeBuildDefinition>();
        for (int n = 0; n < builds.Length; n++)
        {
            EvaluatedNativeItem item = builds[n]; string id = ids[n]; bool cargo = item.ItemType == "LumyteCargoBuild"; bool python = item.ItemType == "LumytePythonBuild";
            string source = NativePaths.Resolve(root, basis, item.Include);
            if (!(cargo || python ? File.Exists(source) : File.Exists(Path.Combine(source, "CMakeLists.txt"))))
            {
                throw new InvalidOperationException("Native source is missing: " + source);
            }

            Dictionary<string, string> options = SemanticMetadata(item);
            string target = Get(item, cargo ? "Package" : "CMakeTarget");
            string kind = Get(item, "ArtifactKind");
            if (!python && (target.Length == 0 || !(cargo ? new[] { "cdylib", "staticlib", "bin" } : new[] { "SharedLibrary", "StaticLibrary" }).Contains(kind)))
            {
                throw new InvalidOperationException("Native target/package and supported ArtifactKind are required.");
            }

            if (python)
            {
                string[] arguments = JsonSerializer.Deserialize<string[]>(Get(item, "Arguments", "[]")) ?? throw new InvalidOperationException("Python Arguments must be an array.");
                Dictionary<string, string> artifacts = JsonSerializer.Deserialize<Dictionary<string, string>>(Get(item, "Artifacts", "{}")) ?? throw new InvalidOperationException("Python Artifacts must be a map.");
                if (artifacts.Count == 0 || artifacts.Keys.Any(name => string.IsNullOrWhiteSpace(name) || name.IndexOfAny(['/', '\\', ':']) >= 0))
                { throw new InvalidOperationException("Python artifact selectors must be nonempty names."); }
                foreach (string path in artifacts.Values)
                {
                    if (Path.IsPathRooted(path)) { throw new InvalidOperationException("Python artifacts must be relative to the isolated output."); }
                    NativePaths.Resolve(root, root, path);
                }
                options["Arguments"] = JsonSerializer.Serialize(new[] { "{root}/" + Path.GetRelativePath(root, source).Replace('\\', '/') }.Concat(arguments));
                options["OutputFiles"] = JsonSerializer.Serialize(artifacts);
            }
            else if (cargo)
            {
                if (kind == "bin" && Get(item, "Binary").Length == 0)
                { throw new InvalidOperationException("Cargo executable builds require an explicit Binary target."); }
                if (kind != "bin" && Get(item, "Binary").Length != 0)
                { throw new InvalidOperationException("Binary is only valid for Cargo executable builds."); }
                options["RustToolchain"] = Get(item, "RustToolchain", DefaultRustToolchain);
                string profile = Get(item, "Profile", configuration == "Debug" ? "dev" : configuration == "Release" ? "release" : "");
                if (profile.Length == 0)
                {
                    throw new InvalidOperationException("Custom configurations require an explicit Cargo profile.");
                }

                options["Profile"] = profile;
            }
            else
            {
                options["Generator"] = Get(item, "Generator", "Ninja");
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (string definition in Get(item, "Definitions").Split(';', StringSplitOptions.RemoveEmptyEntries))
                {
                    string[] pair = definition.Split('=', 2); string key = pair[0];
                    if (pair.Length != 2 || key.Length == 0 || !seen.Add(key) || key.StartsWith("CMAKE_", StringComparison.Ordinal) || key == "LUMYTE_NATIVE_OUTPUT")
                    {
                        throw new InvalidOperationException("Invalid or reserved CMake definition: " + key);
                    }
                }
                if (Get(item, "ToolchainFile").Length > 0)
                {
                    options["ToolchainFile"] = NativePaths.Resolve(root, basis, Get(item, "ToolchainFile"));
                }
            }
            string rid = runtimeIdentifier ?? NativePaths.HostRid;
            if (cargo && rid == "browser-wasm")
            {
                if (kind != "staticlib" || Get(item, "TargetTriple") != "wasm32-unknown-emscripten" || Get(item, "BuildStd").Length == 0)
                { throw new InvalidOperationException("Browser Cargo requires an explicit static library target and BuildStd."); }
            }
            else { NativePaths.ValidateHost(rid); }
            string supportedRids = Get(item, "SupportedRids");
            if (supportedRids.Length > 0)
            {
                string[] supported = supportedRids.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                if (!supported.Contains(rid, StringComparer.Ordinal))
                {
                    throw new InvalidOperationException($"Native build {id} does not support runtime {rid}.");
                }

                options["SupportedRids"] = string.Join(';', supported.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
            }
            var inputs = new List<NativeInput>(); var env = new List<NativeEnvironment>(); var outputs = new List<NativeOutput>();
            foreach (EvaluatedNativeItem? extra in items.Where(i => Get(i, "Build") == id))
            {
                if (extra.ItemType == "LumyteNativeInput")
                {
                    string pattern = Get(extra, "Path"); if (pattern.Length == 0)
                    {
                        throw new InvalidOperationException("NativeInput Path is required.");
                    }

                    string fullPattern = NativePaths.Resolve(root, basis, pattern);
                    string expression = "^" + Regex.Escape(fullPattern.Replace('\\', '/')).Replace(@"\*\*/", "(?:.*/)?").Replace(@"\*\*", ".*").Replace(@"\*", "[^/]*").Replace(@"\?", "[^/]") + "$";
                    string[] files = pattern.IndexOfAny(['*', '?']) < 0 ? (File.Exists(fullPattern) ? new[] { fullPattern } : []) : NativeBuildWorker.EnumerateSourceFiles(root, root).Where(f => Regex.IsMatch(f.Replace('\\', '/'), expression)).Order(StringComparer.Ordinal).ToArray();
                    foreach (string? file in files)
                    {
                        NativePaths.Resolve(root, root, file);
                    }

                    if (Required(extra) && files.Length == 0)
                    {
                        throw new InvalidOperationException("Required native input has no files: " + pattern);
                    }

                    inputs.Add(new(extra.Include, pattern, Required(extra), files));
                }
                else if (extra.ItemType == "LumyteNativeEnvironment")
                {
                    string? value = System.Environment.GetEnvironmentVariable(extra.Include);
                    if (value is null && Required(extra))
                    {
                        throw new InvalidOperationException("Required native environment is unset: " + extra.Include);
                    }

                    env.Add(new(extra.Include, value is not null, NativePaths.Hash(value ?? "")));
                }
                else if (extra.ItemType == "LumyteNativeOutput")
                {
                    string origin = Get(extra, "Origin", "Artifact"); string[] usage = Get(extra, "Usage").Split(';', StringSplitOptions.RemoveEmptyEntries);
                    if (usage.Length == 0 || usage.Any(u => !new[] { "Compile", "Link", "Resource", "Runtime", "Pack", "Publish" }.Contains(u)) || (usage.Contains("Link") && !hasLinkConsumer))
                    {
                        throw new InvalidOperationException("Invalid native output Usage or missing Link consumer.");
                    }

                    if (extra.Include.IndexOfAny(['*', '?']) >= 0)
                    {
                        throw new InvalidOperationException("Output wildcards are forbidden.");
                    }

                    if (origin == "Artifact" && !(python
                        ? JsonSerializer.Deserialize<Dictionary<string, string>>(options["OutputFiles"])!.ContainsKey(extra.Include)
                        : new[] { "Library", "ImportLibrary", "DebugSymbols", "Executable", "StandardLibraryNotices" }.Contains(extra.Include)))
                    {
                        throw new InvalidOperationException("Unknown artifact role.");
                    }
                    if (origin == "Artifact" && extra.Include == "Executable" && !python && !(cargo && kind == "bin"))
                    { throw new InvalidOperationException("Executable output requires a Cargo bin producer."); }

                    if (!new[] { "Artifact", "Project", "BuildOutput" }.Contains(origin))
                    {
                        throw new InvalidOperationException("Unknown output origin.");
                    }

                    if (origin == "Project")
                    {
                        string path = NativePaths.Resolve(root, basis, extra.Include);
                        if (Required(extra) && !File.Exists(path))
                        {
                            throw new InvalidOperationException("Required project output is missing.");
                        }

                        inputs.Add(new(extra.Include, extra.Include, Required(extra), File.Exists(path) ? [path] : []));
                    }
                    if (origin == "BuildOutput") { if (Path.IsPathRooted(extra.Include)) { throw new InvalidOperationException("BuildOutput requires a relative path."); } NativePaths.Resolve(root, root, extra.Include); }
                    string destination = Get(extra, "Destination"); if (destination.Length > 0) { if (Path.IsPathRooted(destination)) { throw new InvalidOperationException("Destination requires a relative path."); } NativePaths.Resolve(root, root, destination); }
                    outputs.Add(new(extra.Include, origin, usage, Required(extra), destination.Length == 0 ? null : destination));
                }
            }
            foreach (string? name in new[] { "PATH", "CC", "CXX", "CFLAGS", "CXXFLAGS", "CPPFLAGS", "LDFLAGS", "AR", "MACOSX_DEPLOYMENT_TARGET", "SDKROOT", "CMAKE_PREFIX_PATH", "LIB", "INCLUDE", "RUSTFLAGS", "CARGO_ENCODED_RUSTFLAGS", "CARGO_HOME", "RUSTUP_HOME", "RUSTC", "RUSTC_WRAPPER", "RUSTC_WORKSPACE_WRAPPER", "RUSTDOCFLAGS", "LIBCLANG_PATH", "BINDGEN_EXTRA_CLANG_ARGS", "LIBPATH", "WindowsSDKVersion", "VCToolsVersion", "WindowsSdkDir", "VCToolsInstallDir", "CPATH", "C_INCLUDE_PATH", "CPLUS_INCLUDE_PATH", "LIBRARY_PATH", "COMPILER_PATH", "GCC_EXEC_PREFIX" })
            {
                if (env.Any(e => e.Name == name))
                {
                    continue;
                }

                string? value = System.Environment.GetEnvironmentVariable(name);
                env.Add(new(name, value is not null, NativePaths.Hash(value ?? "")));
            }

            foreach (string? name in System.Environment.GetEnvironmentVariables().Keys.Cast<string>()
                .Where(n => new[] { "CARGO_PROFILE_", "CARGO_TARGET_", "CC_", "CXX_", "AR_", "CFLAGS_", "CXXFLAGS_", "BINDGEN_EXTRA_CLANG_ARGS_" }.Any(prefix => n.StartsWith(prefix, StringComparison.Ordinal))))
            {
                if (env.Any(e => e.Name == name))
                {
                    continue;
                }

                env.Add(new(name, true, NativePaths.Hash(System.Environment.GetEnvironmentVariable(name)!)));
            }
            if (options.TryGetValue("ToolchainFile", out string? tc))
            {
                inputs.Add(new("ToolchainFile", tc, true, [tc]));
            }

            var nativeProperties = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (EvaluatedNativeItem extra in items.Where(extra => extra.ItemType == "LumyteNativeOutput" && Get(extra, "Build") == id && Get(extra, "Property").Length > 0))
            {
                string property = Get(extra, "Property");
                if (!property.StartsWith("Lumyte", StringComparison.Ordinal) || property.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '_'))
                { throw new InvalidOperationException("Invalid native output property: " + property); }
                if (!nativeProperties.TryAdd(property, extra.Include)) { throw new InvalidOperationException("Duplicate native output property: " + property); }
            }
            string directoryProperty = Get(item, "DirectoryProperty");
            if (directoryProperty.Length > 0) { nativeProperties.Add(directoryProperty, "."); }
            if (nativeProperties.Count > 0) { options["NativeProperties"] = JsonSerializer.Serialize(nativeProperties); }
            result.Add(new(id, python ? "Python" : cargo ? "Cargo" : "CMake", root, project, source, Get(item, "Configuration", configuration), rid, options, inputs, env, outputs));
        }
        return result;
    }
    static Dictionary<string, string> SemanticMetadata(EvaluatedNativeItem item)
    {
        string[] common = ["Id", "Configuration", "ArtifactKind", "SupportedRids", "ToolInputs", "ToolProperties", "DirectoryProperty"];
        string[] allowed = item.ItemType switch
        {
            "LumyteCargoBuild" => [.. common, "Package", "Binary", "Profile", "Features", "NoDefaultFeatures", "TargetTriple", "RustToolchain", "BuildStd", "RustFlags", "EmscriptenSdk", "EmscriptenCache", "NodeExecutable", "PythonExecutable", "IncludeStandardLibraryNotices", "CargoExecutable", "RustcExecutable"],
            "LumytePythonBuild" => [.. common, "Arguments", "Artifacts", "PythonExecutable", "RustToolchain", "CargoExecutable", "RustcExecutable"],
            "LumyteCMakeBuild" => [.. common, "CMakeTarget", "Generator", "Definitions", "ToolchainFile"],
            "LumyteNativeInput" => ["Build", "Path", "Required"],
            "LumyteNativeEnvironment" => ["Build", "Required"],
            "LumyteNativeOutput" => ["Build", "Origin", "Usage", "Required", "Destination", "Property"],
            _ => []
        };
        string[] intrinsic = ["Identity", "FullPath", "RootDir", "Filename", "Extension", "RelativeDir", "Directory",
            "RecursiveDir", "ModifiedTime", "CreatedTime", "AccessedTime", "DefiningProjectFullPath",
            "DefiningProjectDirectory", "DefiningProjectName", "DefiningProjectExtension"];
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((string? name, string? value) in item.Metadata)
        {
            string? canonical = allowed.FirstOrDefault(a => a.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (canonical is not null)
            {
                result[canonical] = value;
            }
            else if (!intrinsic.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"Unknown {item.ItemType} metadata: {name}");
            }
        }
        return result;
    }

}
