using System.Text.Json;
using Lumyte.Build.Native;
using Lumyte.Build.Stages;

namespace Lumyte.Build.Shaders;

/// <summary>Reflection-friendly MSBuild boundary; no MSBuild assembly dependency or nested build.</summary>
public static class GenerationCacheBridge
{
    /// <summary>Runs an ordered declaration list through the same direct cache as repository orchestration.</summary>
    public static void Documentation(string root, string dotnet, string compiler, string output, string[] records)
    {
        dotnet = Resolve(dotnet);
        DeclarationInput[] inputs = records.Select(record =>
        {
            string[] fields = record.Split('|');
            if (fields.Length != 2) { throw new InvalidDataException("Invalid documentation cache metadata."); }
            return new DeclarationInput(fields[0], fields[1]);
        }).ToArray();
        DeclarationCache.ExecuteAsync(root, dotnet, compiler, inputs, Relative(root, output),
            [Path.GetDirectoryName(compiler)!, Path.GetDirectoryName(typeof(object).Assembly.Location)!]).GetAwaiter().GetResult();
    }

    /// <summary>Runs an evaluated shader bundle and retains the normal target's resource paths.</summary>
    public static void Shaders(string root, string dotnet, string tool, string compiler, string output, string[] records, string[] imports, string[] explicitTools)
    {
        dotnet = Resolve(dotnet);
        compiler = Resolve(compiler);
        ShaderInvocation[] shaders = records.Select(record =>
        {
            string[] fields = record.Split('|');
            if (fields.Length != 7) { throw new InvalidDataException("Invalid shader cache metadata."); }
            string stage = fields[3].Length == 0 ? "compute" : fields[3];
            string targets = fields[4] == "<unspecified>" ? (stage is "mesh" or "task" ? "spirv;dxil" : "wgsl;spirv;dxil") : fields[4];
            string[] args = fields[5].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (args.Any(a => !a.StartsWith("-D", StringComparison.Ordinal) || a.Contains('"') || a.Contains('\'')))
            { throw new InvalidDataException("Direct cached shaders require simple -D tokens; use the evaluated adapter for quoted metadata."); }
            return new ShaderInvocation(fields[0], fields[1], fields[2].Length == 0 ? "main" : fields[2], stage, targets, args);
        }).ToArray();
        foreach (ShaderInvocation shader in shaders) { ShaderNativeWorker.Validate(shader); }
        string includeRoot = Path.Combine(root, "tools/shaders/include");
        string[] sourceRoots = shaders.Select(s => Path.GetDirectoryName(s.Source)!)
            .Concat(Directory.Exists(includeRoot) ? new[] { includeRoot } : Array.Empty<string>()).Distinct(StringComparer.Ordinal).ToArray();
        ShaderIncludeDiscovery.Validate(sourceRoots);
        string[] toolInputs = ShaderToolInputs.Discover(dotnet, compiler, explicitTools, root, requireDxil: shaders.Any(shader => shader.Targets.Split(';').Contains("dxil")));
        if (shaders.Any(s => s.Targets.Split(';').Contains("dxil"))) { ShaderToolInputs.ValidateDxil(toolInputs); }
        string[] directories = toolInputs.Where(Directory.Exists)
            .Append(Path.GetDirectoryName(tool)!).Distinct(StringComparer.Ordinal).ToArray();
        var options = new Dictionary<string, string>
        {
            ["Executable"] = dotnet,
            ["ShaderToolAssembly"] = tool,
            ["SlangCompilerPath"] = compiler,
            ["ShaderInvocations"] = JsonSerializer.Serialize(shaders),
            ["ShaderLibraryDirectories"] = JsonSerializer.Serialize(toolInputs.Where(File.Exists).Where(p => Path.GetFileName(p).Contains("dxcompiler", StringComparison.OrdinalIgnoreCase)).Select(p => Path.GetDirectoryName(p)!).Distinct(StringComparer.Ordinal))
        };
        var stageDefinition = new CachedBuildStage("msbuild-shader-bundle-v1",
            imports.Concat(toolInputs.Where(File.Exists)).Append(tool).ToArray(), [Relative(root, output)], options)
        {
            InputDirectories = sourceRoots,
            ToolDirectories = directories,
            EnvironmentNames = ["PATH", "LD_LIBRARY_PATH", "DYLD_LIBRARY_PATH", "SLANG_PATH", "DOTNET_ROOT", "DOTNET_STARTUP_HOOKS", "WindowsSdkDir", "WindowsSDKVersion"]
        };
        new BuildStageCache(root).ExecuteAsync(stageDefinition, async token =>
        {
            if (Directory.Exists(output)) { Directory.Delete(output, true); }
            Directory.CreateDirectory(output);
            string work = Path.Combine(Path.GetFullPath(output), ".work");
            var definition = new NativeBuildDefinition("direct", "Command", root, tool, root, "", "", options, [], [], []);
            NativeBuildResult result = await new ShaderNativeWorker().ExecuteAsync(definition, work, token).ConfigureAwait(false);
            foreach ((string name, string file) in result.Artifacts) { File.Copy(file, Path.Combine(output, name), true); }
            Directory.Delete(work, true);
        }).GetAwaiter().GetResult();
    }

    internal static string Resolve(string command, string? searchPath = null, bool? windows = null)
    {
        string[] names = (windows ?? OperatingSystem.IsWindows()) && !Path.HasExtension(command) ? [command + ".exe", command] : [command];
        IEnumerable<string> candidates = Path.IsPathRooted(command) ? names
            : (searchPath ?? Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
                .SelectMany(directory => names.Select(name => Path.Combine(directory.Trim('"'), name)));
        string path = candidates.FirstOrDefault(File.Exists) ?? throw new FileNotFoundException("Generation tool is missing.", command);
        return new FileInfo(path).ResolveLinkTarget(true)?.FullName ?? Path.GetFullPath(path);
    }

    static string Relative(string root, string path) => Path.GetRelativePath(root, Path.GetFullPath(path, root)).Replace('\\', '/');
}
