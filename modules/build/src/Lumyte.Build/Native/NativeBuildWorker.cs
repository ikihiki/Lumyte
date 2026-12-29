using System.Text.Json;
using Lumyte.Build.Cargo;
using Lumyte.Build.CMake;

namespace Lumyte.Build.Native;

/// <summary>Builds or materializes native producer results without storing transient compiler trees.</summary>
public sealed class NativeBuildWorker : Lumyte.Build.Execution.IBuildActionWorker
{
    /// <summary>Performs collect input files for the build operation.</summary>
    /// <param name="definition">The evaluated native producer and consumer declarations.</param>
    public static IReadOnlyList<string> CollectInputFiles(NativeBuildDefinition definition)
    {
        string source = File.Exists(definition.Source) ? Path.GetDirectoryName(definition.Source)! : definition.Source;
        var sourceFiles = EnumerateSourceFiles(definition.RepositoryRoot, source).ToList();
        if (definition.Kind == "Cargo")
        {
            string metadata = NativeProcess.RunAsync(CargoExecutable(definition), ["metadata", "--format-version", "1", "--locked", "--manifest-path", definition.Source], definition.RepositoryRoot, NativeOutputResolver.Environment(definition, Path.Combine(definition.RepositoryRoot, "artifacts", "native", "metadata"))).GetAwaiter().GetResult();
            using var document = JsonDocument.Parse(metadata);
            foreach (JsonElement package in document.RootElement.GetProperty("packages").EnumerateArray())
            {
                if (package.GetProperty("source").ValueKind != JsonValueKind.Null)
                {
                    continue;
                }

                string manifest = NativePaths.Resolve(definition.RepositoryRoot, definition.RepositoryRoot, package.GetProperty("manifest_path").GetString()!);
                sourceFiles.AddRange(EnumerateSourceFiles(definition.RepositoryRoot, Path.GetDirectoryName(manifest)!));
            }
            string? ancestor = source;
            while (ancestor is not null && Path.GetRelativePath(definition.RepositoryRoot, ancestor) is var relative && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar))
            {
                foreach (string? name in new[] { "Cargo.toml", "Cargo.lock", "rust-toolchain", "rust-toolchain.toml", ".cargo/config", ".cargo/config.toml" })
                {
                    string file = Path.Combine(ancestor, name); if (File.Exists(file))
                    {
                        sourceFiles.Add(NativePaths.Resolve(definition.RepositoryRoot, definition.RepositoryRoot, file));
                    }
                }
                if (ancestor == definition.RepositoryRoot)
                {
                    break;
                }

                ancestor = Path.GetDirectoryName(ancestor);
            }
        }
        return sourceFiles
            .Concat(definition.Inputs.SelectMany(i => i.Files)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
    }
    internal static IEnumerable<string> EnumerateSourceFiles(string root, string directory)
    {
        foreach (string? file in Directory.EnumerateFiles(directory).Order(StringComparer.Ordinal))
        {
            if (file.EndsWith(".pyc", StringComparison.OrdinalIgnoreCase)) { continue; }
            yield return NativePaths.Resolve(root, root, file);
        }

        foreach (string? child in Directory.EnumerateDirectories(directory).Order(StringComparer.Ordinal))
        {
            if (new[] { ".git", "bin", "obj", "artifacts", "target", "node_modules", "build", "cmake-build-debug", "cmake-build-release", "__pycache__", ".pytest_cache" }.Contains(Path.GetFileName(child)))
            {
                continue;
            }

            if (new DirectoryInfo(child).LinkTarget is not null) { NativePaths.Resolve(root, root, child); continue; }
            foreach (string file in EnumerateSourceFiles(root, child))
            {
                yield return file;
            }
        }
    }
    /// <summary>Performs get input key for the build operation.</summary>
    /// <param name="definition">The evaluated native producer and consumer declarations.</param>
    public static string GetInputKey(NativeBuildDefinition definition)
    {
        // Alias/consumer/output-location are not producer identity; output roles are consumer declarations.
        var files = CollectInputFiles(definition).Select(p => new { Path = Path.GetRelativePath(definition.RepositoryRoot, p).Replace('\\', '/'), Hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(p))) });
        return NativePaths.Hash(JsonSerializer.Serialize(new
        {
            Version = 1,
            Engine = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(typeof(NativeBuildWorker).Assembly.Location))),
            definition.Kind,
            Source = Path.GetRelativePath(definition.RepositoryRoot, definition.Source).Replace('\\', '/'),
            definition.Configuration,
            definition.RuntimeIdentifier,
            Toolchain = GetToolchainIdentity(definition),
            Options = definition.Options.Where(p => p.Key is not ("Id" or "ResolvedTools" or "NativeProperties" or "ToolProperties" or "DirectoryProperty" or "ConstantProperties" or "CoveredImports" or "OriginalOutputs")).OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => new { p.Key, Value = NormalizeOption(definition, p.Key, p.Value) }),
            Files = files,
            Inputs = definition.Inputs.Select(i => new { Pattern = NormalizePath(definition, i.Pattern), Present = i.Files.Count > 0 }),
            Environment = definition.Environment.OrderBy(e => e.Name, StringComparer.Ordinal)
        }));
    }
    // Compare recorded producer declarations without inspecting current source/tool bytes or environment.
    internal static string GetDeclarationKey(NativeBuildDefinition definition) => NativePaths.Hash(JsonSerializer.Serialize(new
    {
        definition.Kind,
        Source = NormalizePath(definition, definition.Source),
        definition.Configuration,
        definition.RuntimeIdentifier,
        Options = definition.Options.Where(pair => pair.Key is not ("Id" or "ResolvedTools" or "NativeProperties" or "ToolProperties" or "DirectoryProperty" or "ConstantProperties" or "CoveredImports" or "OriginalOutputs"))
            .OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => new { pair.Key, Value = NormalizeOption(definition, pair.Key, pair.Value) }),
        Inputs = definition.Inputs.Select(input => new { Pattern = NormalizePath(definition, input.Pattern), Files = input.Files.Select(path => NormalizePath(definition, path)).Order(StringComparer.Ordinal).ToArray() }),
        Environment = definition.Environment.OrderBy(environment => environment.Name, StringComparer.Ordinal),
    }));

    /// <summary>Performs get output directory for the build operation.</summary>
    /// <param name="definition">The evaluated native producer and consumer declarations.</param>
    public static string GetOutputDirectory(NativeBuildDefinition definition) => Path.Combine(definition.RepositoryRoot, "artifacts", "native", GetInputKey(definition), "outputs");
    /// <summary>Performs run asynchronously, observing cancellation.</summary>
    /// <param name="definition">The evaluated native producer and consumer declarations.</param>
    /// <param name="cancellationToken">The cancellation request for this operation.</param>
    public async Task<NativeBuildResult> RunAsync(NativeBuildDefinition definition, CancellationToken cancellationToken = default)
    {
        string directory = GetOutputDirectory(definition); Directory.CreateDirectory(directory);
        string work = Path.Combine(Path.GetDirectoryName(directory)!, "work"); Directory.CreateDirectory(work);
        // FileShare.None serializes both direct and planned calls, including separate runner processes.
        FileStream? lease = null;
        while (lease is null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try { lease = new FileStream(directory + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException) { await Task.Delay(100, cancellationToken); }
        }
        using (lease)
        {

            try
            {
                // Producers are cached once, independently of any consumer's Usage/Destination projection.
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, true);
                }

                Directory.CreateDirectory(directory);
                string generated = NativeOutputResolver.GeneratedDirectory(work);
                if (Directory.Exists(generated))
                {
                    Directory.Delete(generated, true);
                }

                Directory.CreateDirectory(generated);
                NativeBuildDefinition producer = definition with { Outputs = [] };
                NativeBuildResult result = definition.Kind switch
                {
                    "Cargo" => await new CargoWorker(CargoExecutable(definition)).ExecuteAsync(producer, work, cancellationToken),
                    "CMake" => await new CMakeWorker(definition.Options.GetValueOrDefault("CMakeExecutable", "cmake")).ExecuteAsync(producer, work, cancellationToken),
                    "Python" => await new Python.PythonWorker().ExecuteAsync(producer, work, cancellationToken),
                    "Command" when definition.Options.GetValueOrDefault("Adapter") == "Shader" => await new Shaders.ShaderNativeWorker().ExecuteAsync(producer, work, cancellationToken),
                    "Command" => await new CommandNativeWorker().ExecuteAsync(producer, work, cancellationToken),
                    _ => throw new InvalidOperationException("Unknown native worker.")
                };
                string Stage(string source, string relative)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string destination = NativePaths.Resolve(directory, directory, relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    File.Copy(source, destination, true);
                    if (!OperatingSystem.IsWindows()) { File.SetUnixFileMode(destination, File.GetUnixFileMode(source)); }
                    return relative.Replace('\\', '/');
                }
                string commandOutput = Path.Combine(work, definition.Options.GetValueOrDefault("Adapter") == "Shader" ? "shader-bundle" : "output");
                var artifacts = result.Artifacts.Where(p => File.Exists(p.Value)).ToDictionary(p => p.Key,
                    p => Stage(NativePaths.Resolve(work, work, p.Value), definition.Kind is "Command" or "Python"
                        ? "artifacts/bundle/" + Path.GetRelativePath(commandOutput, NativePaths.Resolve(commandOutput, commandOutput, p.Value)).Replace('\\', '/')
                        : "artifacts/" + p.Key + "/" + Path.GetFileName(p.Value)));
                var generatedFiles = new List<string>();
                void StageGenerated(string folder)
                {
                    foreach (string? file in Directory.EnumerateFiles(folder).Order(StringComparer.Ordinal))
                    {
                        NativePaths.Resolve(generated, generated, file);
                        generatedFiles.Add(Stage(file, "generated/" + Path.GetRelativePath(generated, file)));
                    }
                    foreach (string? child in Directory.EnumerateDirectories(folder).Order(StringComparer.Ordinal))
                    {
                        NativePaths.Resolve(generated, generated, child);
                        if (new DirectoryInfo(child).LinkTarget is not null)
                        {
                            throw new InvalidOperationException("Generated output directory symlinks are forbidden.");
                        }

                        StageGenerated(child);
                    }
                }
                StageGenerated(generated);
                var projectFiles = new Dictionary<string, string>(StringComparer.Ordinal);
                // Any declared input can be projected as a Project output by an equal-key consumer.
                // Keep the inventory independent of whichever consumer first built the producer.
                foreach (string input in definition.Inputs.SelectMany(item => item.Files).Distinct(StringComparer.Ordinal))
                {
                    string source = NativePaths.Resolve(definition.RepositoryRoot, definition.RepositoryRoot, input);
                    string relative = Path.GetRelativePath(definition.RepositoryRoot, source).Replace('\\', '/');
                    projectFiles[relative] = Stage(source, "project/" + relative);
                }
                var inventory = new NativeProducerInventory(1, artifacts, generatedFiles, projectFiles);
                await File.WriteAllTextAsync(Path.Combine(directory, "native-outputs.json"), JsonSerializer.Serialize(inventory), cancellationToken);
                return ReadResult(definition);
            }
            catch
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, true);
                }

                if (Directory.Exists(work))
                {
                    Directory.Delete(work, true);
                }

                throw;
            }
        }
    }
    /// <summary>Performs execute asynchronously, observing cancellation.</summary>
    /// <param name="plan">The validated immutable build plan.</param>
    /// <param name="action">The authorized action to execute or inspect.</param>
    /// <param name="cancellationToken">The cancellation request for this operation.</param>
    public async Task ExecuteAsync(Lumyte.Build.Planning.BuildPlan plan, Lumyte.Build.Planning.PlannedAction action, CancellationToken cancellationToken)
    {
        if (action.Kind != Lumyte.Build.Planning.ActionKind.Build)
        {
            throw new InvalidOperationException("Native worker only executes explicitly authorized Build actions.");
        }

        NativeBuildDefinition definition = JsonSerializer.Deserialize<NativeBuildDefinition>(action.Payload ?? throw new InvalidOperationException("Native payload missing.")) ?? throw new InvalidOperationException("Invalid native payload.");
        string root = Path.GetFullPath(plan.RepositoryRoot);
        definition = Rebase(definition, root);
        if (GetInputKey(definition) != action.InputKey)
        {
            throw new InvalidOperationException("Native inputs/toolchain changed; replan required.");
        }

        string output = GetOutputDirectory(definition);
        if (action.OutputDirectories.Count() != 1 || NativePaths.Resolve(root, root, action.OutputDirectories[0]) != output)
        {
            throw new InvalidOperationException("Native output directory differs from authorized plan.");
        }

        if (definition.Kind is "Command" or "Python") { definition = CommandNativeWorker.ResolvePrerequisites(definition, plan, action); }
        await RunAsync(definition, cancellationToken);
    }
    /// <summary>Performs rebase for the build operation.</summary>
    /// <param name="definition">The evaluated native producer and consumer declarations.</param>
    /// <param name="repositoryRoot">The repository root used to resolve and validate paths.</param>
    public static NativeBuildDefinition Rebase(NativeBuildDefinition definition, string repositoryRoot)
    {
        string root = Path.GetFullPath(repositoryRoot);
        string RebasePath(string path) => NativePaths.Resolve(root, root, Path.IsPathRooted(path) ? Path.GetRelativePath(definition.RepositoryRoot, path) : path);
        var rebasedOptions = definition.Options.ToDictionary(p => p.Key, p => p.Key == "ToolchainFile" ? RebasePath(p.Value) :
            p.Key == "Definitions" ? string.Join(';', p.Value.Split(';').Select(v => { string[] pair = v.Split('=', 2); return pair.Length == 2 && Path.IsPathRooted(pair[1]) && IsUnderRoot(definition.RepositoryRoot, pair[1]) ? pair[0] + "=" + RebasePath(pair[1]) : v; })) : p.Value);
        return definition with
        {
            RepositoryRoot = root,
            ProjectPath = RebasePath(definition.ProjectPath),
            Source = RebasePath(definition.Source),
            Options = rebasedOptions,
            Inputs = definition.Inputs.Select(i => i with { Pattern = Path.IsPathRooted(i.Pattern) ? RebasePath(i.Pattern) : i.Pattern, Files = i.Files.Select(RebasePath).ToArray() }).ToArray()
        };
    }
    private static string CargoExecutable(NativeBuildDefinition definition) => definition.Options.TryGetValue("CargoExecutable", out string? path)
        ? path : FindCargo(definition.RepositoryRoot);

    static IReadOnlyList<string> GetToolchainIdentity(NativeBuildDefinition definition)
    {
        if (definition.Kind is "Command" or "Python") { return CommandNativeWorker.ToolchainIdentity(definition); }
        bool boundCargo = definition.Kind == "Cargo" && definition.Options.ContainsKey("CargoExecutable");
        bool boundCMake = definition.Kind == "CMake" && definition.Options.ContainsKey("CMakeExecutable");
        string[] commands = boundCargo || boundCMake ? [] : definition.Kind == "Cargo" ? new[] { CargoExecutable(definition), "rustc" } : new[] { "cmake", System.Environment.GetEnvironmentVariable("CXX") ?? (OperatingSystem.IsWindows() ? "cl" : "c++") };
        var result = new List<string>();
        if (boundCargo || boundCMake)
        {
            var toolOptions = definition.Options.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            toolOptions["Executable"] = definition.Options[boundCargo ? "CargoExecutable" : "CMakeExecutable"];
            result.AddRange(CommandNativeWorker.ToolchainIdentity(definition with { Options = toolOptions }));
        }
        foreach (string? command in commands)
        {
            string? full = Path.IsPathRooted(command) ? command : (System.Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator).Select(p => Path.Combine(p, command + (OperatingSystem.IsWindows() && !command.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? ".exe" : ""))).FirstOrDefault(File.Exists);
            if (full is null)
            {
                throw new InvalidOperationException("Native tool is missing: " + command);
            }

            string resolved = new FileInfo(full).ResolveLinkTarget(true)?.FullName ?? full;
            result.Add(Path.GetFileName(command) + ":" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(resolved))));
            if (!OperatingSystem.IsWindows() || command != "cl")
            {
                var arguments = new List<string>();

                arguments.Add("--version");
                result.Add(NativePaths.Hash(NativeProcess.RunAsync(full, arguments, definition.RepositoryRoot, NativeOutputResolver.Environment(definition, Path.Combine(definition.RepositoryRoot, "artifacts", "native", "identity"))).GetAwaiter().GetResult()));
            }
        }

        if (definition.Kind == "Cargo")
        {
            string cargoHome = System.Environment.GetEnvironmentVariable("CARGO_HOME") ??
                Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), ".cargo");
            foreach (string? name in new[] { "config", "config.toml" })
            {
                string config = Path.Combine(cargoHome, name);
                result.Add("cargo-home/" + name + ":" + (File.Exists(config)
                    ? Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(config))) : "absent"));
            }
        }
        if (boundCargo || boundCMake) { return result; }
        foreach (string? value in definition.Options.Values.Concat(new[] { System.Environment.GetEnvironmentVariable("SDKROOT") ?? "" }))
        {
            foreach (string part in value.Split(';'))
            {
                string path = part.Contains('=') ? part[(part.IndexOf('=') + 1)..] : part;
                if (!Path.IsPathRooted(path))
                {
                    continue;
                }

                if (File.Exists(path))
                {
                    result.Add(NormalizePath(definition, path) + ":" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path))));
                }
                else if (Directory.Exists(path))
                {
                    foreach (string? file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
                    {
                        result.Add(NormalizePath(definition, file) + ":" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file))));
                    }
                }
            }
        }
        return result;
    }

    static bool IsUnderRoot(string root, string path)
    {
        string relative = Path.GetRelativePath(root, path);
        return relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar) && !Path.IsPathRooted(relative);
    }
    static string NormalizePath(NativeBuildDefinition definition, string path) =>
        (Path.IsPathRooted(path) && IsUnderRoot(definition.RepositoryRoot, path) ? Path.GetRelativePath(definition.RepositoryRoot, path) : path).Replace('\\', '/');
    // Command options distinguish explicit host paths from portable {root} tokens.
    // Rebasing source must not relabel a fixed host tool as a repository input.
    static string NormalizeOption(NativeBuildDefinition definition, string key, string value)
    {
        // These values include argv/JSON/environment literals. Replacing every backslash
        // aliases different arguments and is not path normalization.
        if (definition.Kind is "Command" or "Python" || key is "CMakeExecutable" or "CargoExecutable" or "RustcExecutable" or "RustSysroot"
            or "ResolvedEnvironment" or "ToolInputs" or "ToolVersions" or "EmscriptenSdk" or "EmscriptenCache" or "NodeExecutable" or "PythonExecutable" or "RustFlags")
        { return value; }
        if (key == "Definitions")
        {
            return value.Replace(definition.RepositoryRoot, "{root}", StringComparison.Ordinal)
                .Replace(definition.RepositoryRoot.Replace('\\', '/'), "{root}", StringComparison.Ordinal);
        }
        return NormalizePath(definition, value);
    }

    /// <summary>Gets the durable artifact inventory directory for a tool-specific producer.</summary>
    /// <param name="definition">The evaluated producer.</param>
    public static string GetArtifactDirectory(NativeBuildDefinition definition) => Path.Combine(GetOutputDirectory(definition),
        definition.Kind is "Command" or "Python" ? "artifacts/bundle" : "artifacts");

    /// <summary>Performs read result for the build operation.</summary>
    /// <param name="definition">The evaluated native producer and consumer declarations.</param>
    public static NativeBuildResult ReadResult(NativeBuildDefinition definition) => ReadResultFromDirectory(definition, GetOutputDirectory(definition));

    /// <summary>Reads an already verified native entry without reevaluating the producer environment or invoking tools.</summary>
    /// <param name="definition">The recorded consumer projection bound to the producer.</param>
    /// <param name="inputKey">The exact producer key whose restored entry the caller has verified.</param>
    public static NativeBuildResult ReadCachedResult(NativeBuildDefinition definition, string inputKey)
    {
        Artifacts.ArtifactPaths.ValidateHash(inputKey);
        string directory = Artifacts.ArtifactPaths.Resolve(definition.RepositoryRoot, "artifacts/native/" + inputKey + "/outputs");
        return ReadResultFromDirectory(definition, directory);
    }

    private static NativeBuildResult ReadResultFromDirectory(NativeBuildDefinition definition, string directory)
    {
        NativeProducerInventory inventory = JsonSerializer.Deserialize<NativeProducerInventory>(File.ReadAllText(Path.Combine(directory, "native-outputs.json")))
            ?? throw new InvalidOperationException("Invalid native producer inventory.");
        if (inventory.SchemaVersion != 1)
        {
            throw new InvalidOperationException("Unsupported native producer inventory.");
        }

        string Resolve(string relative)
        {
            if (Path.IsPathRooted(relative))
            {
                throw new InvalidOperationException("Native inventory requires staged relative paths.");
            }

            string path = NativePaths.Resolve(directory, directory, relative);
            if (!File.Exists(path))
            {
                throw new InvalidOperationException("Staged native inventory file is missing: " + path);
            }

            return path;
        }
        var artifacts = inventory.Artifacts.ToDictionary(p => p.Key, p => Resolve(p.Value));
        foreach (string generated in inventory.GeneratedFiles)
        {
            Resolve(generated);
        }

        var projectFiles = inventory.ProjectFiles.ToDictionary(p => p.Key, p => Resolve(p.Value));
        return NativeOutputResolver.Resolve(definition, directory, artifacts, projectFiles);
    }

    /// <summary>Performs find cargo for the build operation.</summary>
    /// <param name="root">The repository root used to resolve and validate paths.</param>
    public static string FindCargo(string root)
    {
        string home = System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile);
        string filename = OperatingSystem.IsWindows() ? "cargo.exe" : "cargo";
        string? candidate = Path.Combine(home, ".cargo", "bin", filename);
        if (File.Exists(candidate))
        {
            return candidate;
        }

        string tools = Path.Combine(root, "artifacts", "build", "tools");
        if (Directory.Exists(tools))
        {
            candidate = Directory.EnumerateFiles(tools, filename, SearchOption.AllDirectories).Order(StringComparer.Ordinal).FirstOrDefault();
            if (candidate is not null)
            {
                return candidate;
            }
        }
        return filename;
    }
}
