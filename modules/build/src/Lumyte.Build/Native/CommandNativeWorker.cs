using System.Text.Json;
using Lumyte.Build.Artifacts;
using Lumyte.Build.Planning;

namespace Lumyte.Build.Native;

/// <summary>Runs a repository-declared leaf producer using argv and a complete tool/output inventory.</summary>
public sealed class CommandNativeWorker
{
    /// <summary>Identifies the actual executable and explicitly declared tool dependency closure.</summary>
    /// <remarks>Absolute paths identify fixed host tools. Use repository-relative paths or {root} tokens for tools that move with a snapshot.</remarks>
    /// <param name="definition">The command producer definition.</param>
    /// <returns>Canonical content identities, without environment plaintext.</returns>
    public static IReadOnlyList<string> ToolchainIdentity(NativeBuildDefinition definition)
    {
        string executable = ResolveExecutable(definition);
        string[] tools = Read<string[]>(definition, "ToolInputs", []).Append(executable).Distinct(StringComparer.Ordinal).ToArray();
        var identity = new List<string>();
        foreach (string tool in tools.Order(StringComparer.Ordinal))
        {
            bool repositoryRelative = !Path.IsPathRooted(tool) || tool.Contains("{root}", StringComparison.Ordinal)
                || (tool == executable && definition.Options.GetValueOrDefault("Executable", "").Contains("{root}", StringComparison.Ordinal));
            string path = Expand(tool, definition, "", "");
            path = Path.GetFullPath(path, definition.RepositoryRoot);
            if (File.Exists(path)) { Add(path, repositoryRelative); }
            else if (Directory.Exists(path))
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                Visit(path);
                void Visit(string directory)
                {
                    string resolved = new DirectoryInfo(directory).ResolveLinkTarget(true)?.FullName ?? directory;
                    if (!seen.Add(resolved)) { return; }
                    foreach (string entry in Directory.EnumerateFileSystemEntries(resolved).Order(StringComparer.Ordinal))
                    {
                        if (Path.GetFileName(entry) is "__pycache__" or ".pytest_cache" or ".mypy_cache" or ".ruff_cache" || entry.EndsWith(".pyc", StringComparison.OrdinalIgnoreCase)) { continue; }
                        if (Directory.Exists(entry)) { Visit(entry); } else { Add(entry, repositoryRelative); }
                    }
                }
            }
            else { throw new FileNotFoundException("A declared command tool input is missing.", path); }
        }
        foreach (NativeEnvironment environment in definition.Environment)
        {
            string? value = Environment.GetEnvironmentVariable(environment.Name);
            if ((value is not null) != environment.IsSet || NativePaths.Hash(value ?? "") != environment.ValueHash)
            {
                throw new InvalidOperationException("Native environment changed; replan required: " + environment.Name);
            }
        }
        return identity.Order(StringComparer.Ordinal).ToArray();
        void Add(string path, bool repositoryRelative)
        {
            if (identity.Count > 200000) { throw new InvalidOperationException("Command tool closure is too large."); }
            string actual = new FileInfo(path).ResolveLinkTarget(true)?.FullName ?? path;
            string relative = Path.GetRelativePath(definition.RepositoryRoot, path).Replace('\\', '/');
            string label = !repositoryRelative || relative.StartsWith("../", StringComparison.Ordinal) ? Path.GetFullPath(path).Replace('\\', '/') : relative;
            identity.Add(label + ":" + ArtifactPaths.Hash(actual));
        }
    }
    /// <summary>Executes the leaf and resolves only explicitly declared durable output files.</summary>
    /// <param name="definition">The command producer.</param>
    /// <param name="workingDirectory">The isolated producer work directory.</param>
    /// <param name="cancellationToken">The cancellation request.</param>
    /// <returns>The raw artifact inventory, ready for common staging.</returns>
    public async Task<NativeBuildResult> ExecuteAsync(NativeBuildDefinition definition, string workingDirectory, CancellationToken cancellationToken = default)
    {
        _ = ToolchainIdentity(definition);
        string output = Path.Combine(workingDirectory, "output");
        if (Directory.Exists(output)) { Directory.Delete(output, true); }
        Directory.CreateDirectory(output);
        Directory.CreateDirectory(Path.Combine(workingDirectory, "invocation", ".fallout"));
        string[] arguments = Read<string[]>(definition, "Arguments", []).Select(argument => Expand(argument, definition, workingDirectory, output)).ToArray();
        if (arguments.Length == 0) { throw new InvalidDataException("Command producer arguments must be explicit."); }
        await NativeProcess.RunAsync(ResolveExecutable(definition), arguments, definition.RepositoryRoot,
            NativeOutputResolver.Environment(definition, workingDirectory), cancellationToken);
        Dictionary<string, string> declared = Read<Dictionary<string, string>>(definition, "OutputFiles", []);
        if (declared.Count == 0) { throw new InvalidDataException("Command producer durable outputs must be declared."); }
        string[] optional = Read<string[]>(definition, "OptionalOutputs", []);
        var artifacts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((string selector, string relative) in declared)
        {
            if (string.IsNullOrWhiteSpace(selector) || selector.Split('/', '\\').Any(p => p is ".." or "." or "")) { throw new InvalidDataException("Invalid command artifact selector."); }
            string file = ArtifactPaths.Resolve(output, relative.Replace('\\', '/'));
            if (!File.Exists(file))
            {
                if (optional.Contains(selector, StringComparer.Ordinal)) { continue; }
                throw new FileNotFoundException("The command did not produce a declared artifact: " + selector, file);
            }
            artifacts.Add(selector, file);
        }
        return new([]) { Artifacts = artifacts };
    }
    /// <summary>Resolves previously built tool projects without invoking MSBuild or compiling.</summary>
    /// <param name="definition">The producer definition.</param>
    /// <param name="plan">The validated plan.</param>
    /// <param name="action">The producer's authorized action.</param>
    /// <returns>A runtime-only projection carrying resolved tool locations.</returns>
    public static NativeBuildDefinition ResolvePrerequisites(NativeBuildDefinition definition, BuildPlan plan, PlannedAction action)
    {
        string[] projects = Read<string[]>(definition, "PrerequisiteProjects", []);
        if (projects.Length == 0) { return definition; }
        Dictionary<string, string> assemblies = Read<Dictionary<string, string>>(definition, "ToolAssemblies", []);
        var resolved = Read<Dictionary<string, string>>(definition, "ResolvedTools", []).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        foreach (string project in projects)
        {
            string relative = project.Replace('\\', '/');
            PlannedAction[] candidates = plan.Actions.Where(candidate => candidate.Kind == ActionKind.Build && candidate.ProjectPath == relative && action.PrerequisiteIds.Contains(candidate.Id)).ToArray();
            if (candidates.Length != 1) { throw new InvalidOperationException("Ambiguous or unplanned command tool prerequisite: " + project); }
            PlannedAction producer = candidates[0];
            string filename = assemblies.GetValueOrDefault(project, Path.GetFileNameWithoutExtension(project) + ".dll");
            if (Path.GetFileName(filename) != filename) { throw new InvalidDataException("Tool assembly name must be a filename."); }
            string? path = producer.OutputDirectories.Select(directory => ArtifactPaths.Resolve(plan.RepositoryRoot, directory + "/" + filename)).FirstOrDefault(File.Exists);
            if (path is null) { throw new FileNotFoundException("The prepared command tool is missing: " + project); }
            resolved[project] = path;
        }
        var options = definition.Options.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        options["ResolvedTools"] = JsonSerializer.Serialize(resolved);
        return definition with { Options = options };
    }
    private static string Expand(string argument, NativeBuildDefinition definition, string work, string output)
    {
        string value = argument.Replace("{root}", definition.RepositoryRoot, StringComparison.Ordinal)
            .Replace("{work}", work, StringComparison.Ordinal).Replace("{output}", output, StringComparison.Ordinal)
            .Replace("{invocation}", Path.Combine(work, "invocation"), StringComparison.Ordinal);
        foreach ((string project, string path) in Read<Dictionary<string, string>>(definition, "ResolvedTools", []))
        {
            value = value.Replace("{tool:" + project + "}", path, StringComparison.Ordinal);
        }
        if (value.Contains("{tool:", StringComparison.Ordinal)) { throw new InvalidOperationException("A command requires an unprepared tool project."); }
        return value;
    }
    private static string ResolveExecutable(NativeBuildDefinition definition)
    {
        if (!definition.Options.TryGetValue("Executable", out string? command) || string.IsNullOrWhiteSpace(command)) { throw new InvalidDataException("Command executable must be declared."); }
        command = Expand(command, definition, "", "");
        if (Path.IsPathRooted(command))
        {
            if (!File.Exists(command)) { throw new FileNotFoundException("Command executable is missing.", command); }
            return command;
        }
        foreach (string directory in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            string path = Path.Combine(directory, command + (OperatingSystem.IsWindows() && !command.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? ".exe" : ""));
            if (File.Exists(path)) { return path; }
        }
        throw new FileNotFoundException("Command executable is missing.", command);
    }
    private static T Read<T>(NativeBuildDefinition definition, string name, T fallback) => definition.Options.TryGetValue(name, out string? json)
        ? JsonSerializer.Deserialize<T>(json) ?? throw new InvalidDataException("Invalid command option: " + name) : fallback;
}
