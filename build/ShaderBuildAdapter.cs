using System.Text.Json;
using Lumyte.Build.Native;
using Lumyte.Build.Planning;
using Lumyte.Build.Shaders;

namespace Lumyte.Build;

/// <summary>Converts evaluated shader metadata into a single project-variant producer.</summary>
internal sealed class ShaderBuildAdapter(string canonicalRoot, string dotnetExecutable) : IProjectBuildAdapter
{
    Task<IReadOnlyList<NativeBuildDefinition>> IProjectBuildAdapter.ReadAsync(string root, string project,
        IReadOnlyDictionary<string, string> effectiveprops, JsonElement evaluation, CancellationToken token)
    {
        var properties = new Dictionary<string, string>(effectiveprops, StringComparer.OrdinalIgnoreCase) { ["DotNetHostPath"] = dotnetExecutable, ["LumyteShaderCanonicalRoot"] = canonicalRoot };
        return ReadAsync(root, project, properties, evaluation, token);
    }

    internal static readonly string[] PropertyNames = ["SlangCompilerPath", "LumyteShaderToolInputs", "LumyteShaderToolPath", "DotNetHostPath", "MSBuildAllProjects", "Configuration", "RuntimeIdentifier", "NoBuild", "DesignTimeBuild"];
    public static Task<IReadOnlyList<NativeBuildDefinition>> ReadAsync(string root, string project,
        IReadOnlyDictionary<string, string> effectiveprops, JsonElement evaluation, CancellationToken token)
    {
        if (!evaluation.TryGetProperty("Items", out JsonElement items) || !items.TryGetProperty("SlangShader", out JsonElement shaders) || shaders.GetArrayLength() == 0)
        {
            return Task.FromResult<IReadOnlyList<NativeBuildDefinition>>([]);
        }

        root = Path.GetFullPath(root);
        project = Path.GetFullPath(project, root);
        var properties = new Dictionary<string, string>(effectiveprops, StringComparer.OrdinalIgnoreCase);
        if (evaluation.TryGetProperty("Properties", out JsonElement props))
        {
            foreach (JsonProperty p in props.EnumerateObject())
            {
                properties[p.Name] = p.Value.GetString() ?? "";
            }
        }

        string Get(string name, string fallback = "") => properties.TryGetValue(name, out string? value) && value.Length > 0 ? value : fallback;
        if (Get("DesignTimeBuild") == "true" || Get("NoBuild") == "true")
        {
            return Task.FromResult<IReadOnlyList<NativeBuildDefinition>>([]);
        }

        string dotnet = Resolve(Get("DotNetHostPath", Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet"));
        string compiler = Resolve(Get("SlangCompilerPath", "slangc"));
        string toolProject = Path.Combine(root, "tools/shaders/Lumyte.ShaderCompiler/Lumyte.ShaderCompiler.csproj");
        string tool = Get("LumyteShaderToolPath");
        var invocations = new List<ShaderInvocation>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        var outputs = new List<NativeOutput>();
        foreach (JsonElement item in shaders.EnumerateArray())
        {
            string Meta(string name, string fallback = "") => item.TryGetProperty(name, out JsonElement value) ? value.GetString() ?? "" : fallback;
            string stage = Meta("Stage", "compute");
            string[] arguments = Tokenize(Meta("Defines"));
            // Only defines are accepted initially. Arbitrary flags may introduce untracked search roots.
            if (arguments.Any(a => !a.StartsWith("-D", StringComparison.Ordinal) || a.Length == 2))
            {
                throw new InvalidDataException("Cached shaders currently require Defines tokens of the form -Dname[=value]; other compiler flags need explicit discovery.");
            }

            var invocation = new ShaderInvocation(Path.GetRelativePath(root, Path.GetFullPath(Meta("FullPath", Meta("Identity")), Path.GetDirectoryName(project)!)).Replace('\\', '/'),
                Meta("ResourceName"), Meta("EntryPoint", "main"), stage, Meta("Targets", stage is "mesh" or "task" ? "spirv;dxil" : "wgsl;spirv;dxil"), arguments);
            ShaderNativeWorker.Validate(invocation);
            if (!names.Add(invocation.ResourceName))
            {
                throw new InvalidDataException("Duplicate shader ResourceName.");
            }

            invocations.Add(invocation);
            outputs.Add(new(invocation.ResourceName + ".lshader", "Artifact", ["Resource"], true, invocation.ResourceName + ".lshader"));
        }
        string[] imports = Get("MSBuildAllProjects").Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(path => Path.GetFullPath(path, Path.GetDirectoryName(project)!))
            .Where(path => !(path.Split(Path.DirectorySeparatorChar).Contains("obj", StringComparer.Ordinal)
                && (path.EndsWith(".nuget.g.props", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".nuget.g.targets", StringComparison.OrdinalIgnoreCase))))
            .Distinct(StringComparer.Ordinal).ToArray();
        bool RepositoryInput(string path)
        {
            string relative = Path.GetRelativePath(root, path);
            return !Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
        }
        var inputs = imports.Where(RepositoryInput).Append(project).Select(path => new NativeInput("shader-import", path, true, [path])).ToList();
        foreach (string directory in new[] { Path.Combine(root, "tools/shaders"), Path.Combine(root, "src/Graphics/Lumyte.Graphics.Shaders"), Path.Combine(root, "src/Graphics/Lumyte.Graphics.Abstractions") })
        {
            inputs.Add(new("shader-tool-source", directory, true, Directory.GetFiles(directory, "*", SearchOption.AllDirectories).Where(p => !p.Split(Path.DirectorySeparatorChar).Any(s => s is "bin" or "obj")).ToArray()));
        }
        string[] searchRoots = invocations.Select(i => Path.GetDirectoryName(Path.GetFullPath(i.Source, root))!)
            .Append(Path.Combine(root, "tools/shaders/include")).Distinct(StringComparer.Ordinal).ToArray();
        ShaderIncludeDiscovery.Validate(searchRoots);
        string[] toolInputs = ShaderToolInputs.Discover(dotnet, compiler, Get("LumyteShaderToolInputs").Split(';', StringSplitOptions.RemoveEmptyEntries), Get("LumyteShaderCanonicalRoot", root), requireDxil: invocations.Any(invocation => invocation.Targets.Split(';').Contains("dxil")))
            .Concat(imports.Where(path => !RepositoryInput(path))).Distinct(StringComparer.Ordinal).ToArray();
        if (invocations.Any(i => i.Targets.Split(';').Contains("dxil"))) { ShaderToolInputs.ValidateDxil(toolInputs); }
        // Source is the project directory; shader search-root membership is bound by ToolInputs.
        var options = new Dictionary<string, string>
        {
            ["Adapter"] = "Shader",
            ["Executable"] = dotnet,
            ["Arguments"] = "[]",
            ["ShaderToolAssembly"] = tool.Length > 0 ? Path.GetFullPath(tool, root) : "",
            ["SlangCompilerPath"] = compiler,
            ["ShaderLibraryDirectories"] = JsonSerializer.Serialize(toolInputs.Where(File.Exists).Where(p => Path.GetFileName(p).Contains("dxcompiler", StringComparison.OrdinalIgnoreCase)).Select(p => Path.GetDirectoryName(p)!).Distinct(StringComparer.Ordinal)),
            ["ShaderInvocations"] = JsonSerializer.Serialize(invocations),
            ["PrerequisiteProjects"] = JsonSerializer.Serialize(new[] { Path.GetRelativePath(root, toolProject).Replace('\\', '/') }),
            ["ConstantProperties"] = JsonSerializer.Serialize(new Dictionary<string, string> { ["LumyteShaderPrepared"] = "true" }),
            ["CoveredImports"] = JsonSerializer.Serialize(new[] { Path.Combine(root, "tools/shaders/Slang.targets") }),
            ["ToolInputs"] = JsonSerializer.Serialize(toolInputs.Concat(searchRoots.Select(path => "{root}/" + Path.GetRelativePath(root, path).Replace('\\', '/'))).ToArray()),
            ["OutputFiles"] = JsonSerializer.Serialize(invocations.SelectMany(s => new[] { s.ResourceName + ".lshader" }.Concat(s.Targets.Split(';').SelectMany(t => new[] { s.ResourceName + "." + (t == "spirv" ? "spv" : t), s.ResourceName + "." + (t == "spirv" ? "spv" : t) + ".reflection.json" }))).ToDictionary(n => n, n => n))
        };
        return Task.FromResult<IReadOnlyList<NativeBuildDefinition>>([new("shader-bundle", "Command", root, project, Path.GetDirectoryName(project)!, Get("Configuration", "Release"), Get("RuntimeIdentifier"), options, inputs, new[] { "PATH", "LD_LIBRARY_PATH", "DYLD_LIBRARY_PATH", "SLANG_PATH", "DOTNET_ROOT", "DOTNET_STARTUP_HOOKS", "WindowsSdkDir", "WindowsSDKVersion" }.Select(name =>
        {
            string? value = Environment.GetEnvironmentVariable(name);
            return new NativeEnvironment(name, value is not null, Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(value ?? ""))));
        }).ToArray(), outputs)]);
    }

    internal static string Resolve(string value, string? searchPath = null, bool? windows = null)
    {
        string[] names = (windows ?? OperatingSystem.IsWindows()) && !Path.HasExtension(value) ? [value + ".exe", value] : [value];
        IEnumerable<string> candidates = Path.IsPathRooted(value)
            ? names
            : (searchPath ?? Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
                .SelectMany(directory => names.Select(name => Path.Combine(directory.Trim('"'), name)));
        string? path = candidates.FirstOrDefault(File.Exists);
        if (path is null || !File.Exists(path))
        {
            throw new InvalidOperationException("Shader tool is unavailable: " + value);
        }

        return new FileInfo(path).ResolveLinkTarget(true)?.FullName ?? Path.GetFullPath(path);
    }

    static string[] Tokenize(string text)
    {
        var result = new List<string>(); var word = new System.Text.StringBuilder(); char quote = '\0';
        foreach (char c in text)
        {
            if (c is '\'' or '"')
            {
                if (quote == c)
                {
                    quote = '\0';
                }
                else if (quote == '\0')
                {
                    quote = c;
                }
                else
                {
                    word.Append(c);
                }
            }
            else if (char.IsWhiteSpace(c) && quote == '\0') { if (word.Length > 0) { result.Add(word.ToString()); word.Clear(); } }
            else
            {
                word.Append(c);
            }
        }
        if (quote != '\0')
        {
            throw new InvalidDataException("Unterminated shader Defines quote.");
        }

        if (word.Length > 0)
        {
            result.Add(word.ToString());
        }

        return result.ToArray();
    }
}
