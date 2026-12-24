using System.Text.Json;
using Lumyte.Build.Native;

namespace Lumyte.Build.CMake;

/// <summary>Configures and builds one CMake target and discovers outputs through the File API.</summary>
/// <param name="executable">The executable used by this operation.</param>
public sealed class CMakeWorker(string executable = "cmake")
{
    /// <summary>Performs execute asynchronously, observing cancellation.</summary>
    /// <param name="definition">The evaluated native producer and consumer declarations.</param>
    /// <param name="outputDirectory">The output directory used by this operation.</param>
    /// <param name="cancellationToken">The cancellation request for this operation.</param>
    public async Task<NativeBuildResult> ExecuteAsync(NativeBuildDefinition definition, string outputDirectory, CancellationToken cancellationToken = default)
    {
        NativePaths.ValidateHost(definition.RuntimeIdentifier);
        Directory.CreateDirectory(NativeOutputResolver.GeneratedDirectory(outputDirectory));
        string build = Path.Combine(outputDirectory, "cmake");
        string query = Path.Combine(build, ".cmake", "api", "v1", "query"); Directory.CreateDirectory(query);
        await File.WriteAllTextAsync(Path.Combine(query, "codemodel-v2"), "", cancellationToken);
        IReadOnlyDictionary<string, string> options = definition.Options; string generator = options.GetValueOrDefault("Generator", "Ninja");
        var args = new List<string> { "-S", definition.Source, "-B", build, "-G", generator, "-DLUMYTE_NATIVE_OUTPUT=" + NativeOutputResolver.GeneratedDirectory(outputDirectory) };
        if (!(generator.Contains("Multi-Config", StringComparison.Ordinal) || generator.StartsWith("Visual Studio", StringComparison.Ordinal) || generator == "Xcode"))
        {
            args.Add("-DCMAKE_BUILD_TYPE=" + definition.Configuration);
        }

        if (options.TryGetValue("ToolchainFile", out string? toolchain))
        {
            args.Add("-DCMAKE_TOOLCHAIN_FILE=" + toolchain);
        }

        if (options.TryGetValue("Definitions", out string? definitions))
        {
            foreach (string value in definitions.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                args.Add("-D" + value);
            }
        }

        IReadOnlyDictionary<string, string?> environment = NativeOutputResolver.Environment(definition, outputDirectory);
        await NativeProcess.RunAsync(executable, args, definition.RepositoryRoot, environment, cancellationToken);
        await NativeProcess.RunAsync(executable, ["--build", build, "--config", definition.Configuration, "--target", options["CMakeTarget"]], definition.RepositoryRoot, environment, cancellationToken);
        string reply = Path.Combine(build, ".cmake", "api", "v1", "reply");
        string indexPath = Directory.GetFiles(reply, "index-*.json").Order(StringComparer.Ordinal).Last();
        using var index = JsonDocument.Parse(await File.ReadAllTextAsync(indexPath, cancellationToken));
        string modelFile = index.RootElement.GetProperty("reply").GetProperty("codemodel-v2").GetProperty("jsonFile").GetString()!;
        using var model = JsonDocument.Parse(await File.ReadAllTextAsync(NativePaths.Resolve(reply, reply, modelFile), cancellationToken));
        JsonElement[] configurations = model.RootElement.GetProperty("configurations").EnumerateArray().Where(c => c.GetProperty("name").GetString() is "" || c.GetProperty("name").GetString() == definition.Configuration).ToArray();
        if (configurations.Length != 1)
        {
            throw new InvalidOperationException("CMake configuration is missing or ambiguous.");
        }

        JsonElement[] targets = configurations[0].GetProperty("targets").EnumerateArray().Where(t => t.GetProperty("name").GetString() == options["CMakeTarget"]).ToArray();
        if (targets.Length != 1)
        {
            throw new InvalidOperationException("CMake target is missing or ambiguous.");
        }

        using var target = JsonDocument.Parse(await File.ReadAllTextAsync(NativePaths.Resolve(reply, reply, targets[0].GetProperty("jsonFile").GetString()!), cancellationToken));
        string expected = options["ArtifactKind"] == "StaticLibrary" ? "STATIC_LIBRARY" : "SHARED_LIBRARY";
        if (target.RootElement.GetProperty("type").GetString() != expected)
        {
            throw new InvalidOperationException("CMake target kind mismatch.");
        }

        string[] artifacts = target.RootElement.GetProperty("artifacts").EnumerateArray().Select(a => NativePaths.Resolve(outputDirectory, build, a.GetProperty("path").GetString()!)).ToArray();
        string[] libraries = artifacts.Where(a => Path.GetExtension(a) != ".pdb" && !(expected == "SHARED_LIBRARY" && Path.GetExtension(a) == ".lib")).ToArray();
        if (libraries.Length != 1 || !File.Exists(libraries[0]))
        {
            throw new InvalidOperationException("CMake library is missing or ambiguous.");
        }

        var roles = new Dictionary<string, string> { ["Library"] = libraries[0] };
        foreach (string? artifact in artifacts.Except(libraries))
        {
            roles[Path.GetExtension(artifact) == ".pdb" ? "DebugSymbols" : "ImportLibrary"] = artifact;
        }

        return NativeOutputResolver.Resolve(definition, outputDirectory, roles);
    }
}
