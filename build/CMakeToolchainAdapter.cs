using System.Text.Json;
using Lumyte.Build.Native;

namespace Lumyte.Build;

/// <summary>Resolves CMake, its build executor and compiler payloads without product-specific SDK logic.</summary>
internal sealed class CMakeToolchainAdapter
{
    internal async Task<NativeBuildDefinition> ResolveAsync(NativeBuildDefinition definition, CancellationToken token)
    {
        if (definition.Kind != "CMake") { return definition; }
        token.ThrowIfCancellationRequested();
        string Tool(string name)
        {
            string filename = name + (OperatingSystem.IsWindows() ? ".exe" : "");
            return (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
                .Select(directory => Path.GetFullPath(Path.Combine(directory, filename))).FirstOrDefault(File.Exists)
                ?? throw new FileNotFoundException("The selected CMake tool is not prepared: " + name);
        }
        string cmake = Tool("cmake");
        var versions = new Dictionary<string, string>();
        versions["CMake"] = await NativeProcess.RunAsync(cmake, ["--version"], definition.RepositoryRoot, cancellationToken: token).ConfigureAwait(false);
        string resolved = new FileInfo(cmake).ResolveLinkTarget(true)?.FullName ?? cmake;
        string share = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(resolved)!, "../share"));
        var payloads = NativeToolResolver.DeclaredToolInputs(definition).Concat(NativeToolResolver.CompilerInputs()).Append(cmake).ToList();
        if (Directory.Exists(share)) { payloads.AddRange(Directory.EnumerateDirectories(share, "cmake*")); }
        if (definition.Options.GetValueOrDefault("Generator", "Ninja").StartsWith("Ninja", StringComparison.Ordinal))
        {
            string ninja = Tool("ninja"); payloads.Add(ninja);
            versions["Ninja"] = await NativeProcess.RunAsync(ninja, ["--version"], definition.RepositoryRoot, cancellationToken: token).ConfigureAwait(false);
        }
        var options = definition.Options.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        options["CMakeExecutable"] = cmake;
        options["ToolVersions"] = JsonSerializer.Serialize(versions);
        options["ToolInputs"] = JsonSerializer.Serialize(payloads.Distinct(StringComparer.Ordinal).ToArray());
        NativeToolResolver.BindToolProperties(options, new Dictionary<string, string> { ["CMake"] = cmake });
        return definition with { Options = options };
    }
}
