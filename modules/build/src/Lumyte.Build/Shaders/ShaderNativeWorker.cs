using System.Text.Json;
using Lumyte.Build.Native;

namespace Lumyte.Build.Shaders;

/// <summary>An evaluated shader invocation; argument arrays preserve token boundaries.</summary>
public sealed record ShaderInvocation(string Source, string ResourceName, string EntryPoint, string Stage, string Targets, string[] Arguments);

/// <summary>Runs already-built shader tools without MSBuild or planner re-entry.</summary>
public sealed class ShaderNativeWorker
{
    /// <summary>Produces a project-variant bundle for the shared native inventory writer.</summary>
    public async Task<NativeBuildResult> ExecuteAsync(NativeBuildDefinition definition, string work, CancellationToken cancellationToken = default)
    {
        string tool = definition.Options.GetValueOrDefault("ShaderToolAssembly", "");
        if (definition.Options.TryGetValue("ResolvedTools", out string? resolved))
        {
            Dictionary<string, string> tools = JsonSerializer.Deserialize<Dictionary<string, string>>(resolved) ?? [];
            string project = JsonSerializer.Deserialize<string[]>(definition.Options["PrerequisiteProjects"])![0];
            tool = tools[project];
        }
        if (!File.Exists(tool)) { throw new InvalidOperationException("Shader compiler prerequisite output is missing: " + tool); }
        ShaderInvocation[] shaders = JsonSerializer.Deserialize<ShaderInvocation[]>(definition.Options["ShaderInvocations"])
            ?? throw new InvalidDataException("Missing shader invocations.");
        string output = Path.Combine(work, "shader-bundle");
        if (Directory.Exists(output)) { Directory.Delete(output, true); }
        Directory.CreateDirectory(output);
        var artifacts = new Dictionary<string, string>(StringComparer.Ordinal);
        var environment = new Dictionary<string, string?>(NativeOutputResolver.Environment(definition, work), StringComparer.Ordinal);
        if (definition.Options.TryGetValue("ShaderLibraryDirectories", out string? libraryJson))
        {
            string[] libraries = JsonSerializer.Deserialize<string[]>(libraryJson) ?? [];
            if (libraries.Length > 0)
            {
                string variable = LibrarySearchVariable(OperatingSystem.IsWindows(), OperatingSystem.IsMacOS());
                environment[variable] = string.Join(Path.PathSeparator, libraries.Append(Environment.GetEnvironmentVariable(variable) ?? ""));
            }
        }
        try
        {
            foreach (ShaderInvocation shader in shaders)
            {
                Validate(shader);
                string destination = Path.Combine(output, shader.ResourceName + ".lshader");
                await NativeProcess.RunAsync(definition.Options["Executable"],
                    new[] { tool, Path.GetFullPath(shader.Source, definition.RepositoryRoot), destination, shader.EntryPoint, shader.Stage, shader.Targets, definition.Options["SlangCompilerPath"] }.Concat(shader.Arguments),
                    definition.RepositoryRoot, environment, cancellationToken).ConfigureAwait(false);
                foreach (string suffix in new[] { "lshader" }.Concat(shader.Targets.Split(';').SelectMany(t => new[] { Extension(t), Extension(t) + ".reflection.json" })))
                {
                    string name = shader.ResourceName + "." + suffix;
                    string path = Path.Combine(output, name);
                    if (!File.Exists(path)) { throw new InvalidDataException("Shader tool omitted declared output: " + name); }
                    artifacts.Add(name, path);
                }
            }
            return new NativeBuildResult([]) { Artifacts = artifacts };
        }
        catch
        {
            Directory.Delete(output, true);
            throw;
        }
    }

    /// <summary>Rejects invalid metadata before a compiler or cache lookup is used.</summary>
    public static void Validate(ShaderInvocation shader)
    {
        if (string.IsNullOrWhiteSpace(shader.ResourceName) || shader.ResourceName.IndexOfAny(['/', '\\']) >= 0 || shader.ResourceName is "." or "..")
        { throw new InvalidDataException("SlangShader ResourceName must be a single safe filename."); }
        if (!new[] { "vertex", "fragment", "compute", "mesh", "task" }.Contains(shader.Stage))
        { throw new InvalidDataException("Unknown shader stage."); }
        string[] targets = shader.Targets.Split(';');
        if (targets.Distinct(StringComparer.Ordinal).Count() != targets.Length ||
            targets.Any(t => t is not ("wgsl" or "spirv" or "dxil")) ||
            (shader.Stage is "mesh" or "task" && targets.Contains("wgsl")))
        { throw new InvalidDataException("Invalid shader target set."); }
    }

    internal static string LibrarySearchVariable(bool windows, bool macos) => windows ? "PATH" : macos ? "DYLD_LIBRARY_PATH" : "LD_LIBRARY_PATH";

    static string Extension(string target) => target switch { "wgsl" => "wgsl", "spirv" => "spv", "dxil" => "dxil", _ => throw new InvalidDataException("Unknown shader target.") };
}
