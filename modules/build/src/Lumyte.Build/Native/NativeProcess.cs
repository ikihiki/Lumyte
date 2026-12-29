using System.Diagnostics;

namespace Lumyte.Build.Native;

/// <summary>Executes native tools with explicit arguments, environment, and cancellation.</summary>
public static class NativeProcess
{
    /// <summary>Performs run asynchronously, observing cancellation.</summary>
    /// <param name="executable">The executable used by this operation.</param>
    /// <param name="arguments">The arguments used by this operation.</param>
    /// <param name="workingDirectory">The working directory used by this operation.</param>
    /// <param name="environment">The environment used by this operation.</param>
    /// <param name="cancellationToken">The cancellation request for this operation.</param>
    public static async Task<string> RunAsync(string executable, IEnumerable<string> arguments, string workingDirectory,
            IReadOnlyDictionary<string, string?>? environment = null, CancellationToken cancellationToken = default)
    {
        var start = new ProcessStartInfo(executable) { WorkingDirectory = workingDirectory, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        if (environment is not null)
        {
            foreach (KeyValuePair<string, string?> pair in environment)
            {
                start.Environment[pair.Key] = pair.Value;
            }
        }

        using var process = new Process { StartInfo = start };
        cancellationToken.ThrowIfCancellationRequested();
        process.Start();
        Task<string> stdout = process.StandardOutput.ReadToEndAsync(); Task<string> stderr = process.StandardError.ReadToEndAsync();
        try { await process.WaitForExitAsync(cancellationToken); }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }

            await process.WaitForExitAsync(CancellationToken.None);
            await Task.WhenAll(stdout, stderr);
            throw;
        }
        await Task.WhenAll(stdout, stderr);
        // Tool output may contain declared secrets; callers never put it in persisted diagnostics.
        if (process.ExitCode != 0)
        {
            string output = (await stderr) + "\n" + (await stdout);
            string category = FailureCategory(output);
            throw new InvalidOperationException($"Native tool {Path.GetFileName(executable)} failed with exit code {process.ExitCode}. Diagnostic category: {category} (advisory; tool output withheld).");
        }

        return await stdout;
    }

    // Return only fixed labels. Never persist snippets, paths, arguments or environment values.
    private static string FailureCategory(string output)
    {
        if (output.Contains("HTTPError", StringComparison.Ordinal) || output.Contains("URLError", StringComparison.Ordinal)
            || output.Contains("TimeoutError", StringComparison.Ordinal)) { return "network-or-http"; }
        if (output.Contains("ModuleNotFoundError", StringComparison.Ordinal)) { return "python-module-missing"; }
        if (output.Contains("ImportError", StringComparison.Ordinal)) { return "python-import"; }
        if (output.Contains("cannot open shared object file", StringComparison.Ordinal)
            || output.Contains("wrong ELF class", StringComparison.Ordinal)
            || output.Contains("DLL load failed", StringComparison.Ordinal)) { return "dynamic-library-load"; }
        if (output.Contains("SHA-256 mismatch", StringComparison.Ordinal)) { return "source-integrity"; }
        if (output.Contains("Host C SDK", StringComparison.Ordinal)) { return "host-c-sdk"; }
        if (output.Contains("FileNotFoundError", StringComparison.Ordinal)) { return "file-or-tool-missing"; }
        if (output.Contains("CalledProcessError", StringComparison.Ordinal)) { return "child-process"; }
        return "unclassified";
    }
}

/// <summary>Resolves native output requests against producer artifacts and declared inputs.</summary>
public static class NativeOutputResolver
{
    /// <summary>Performs generated directory for the build operation.</summary>
    /// <param name="outputDirectory">The output directory used by this operation.</param>
    public static string GeneratedDirectory(string outputDirectory) => Path.Combine(outputDirectory, "generated");

    /// <summary>Performs resolve for the build operation.</summary>
    /// <param name="definition">The evaluated native producer and consumer declarations.</param>
    /// <param name="outputDirectory">The output directory used by this operation.</param>
    /// <param name="artifacts">The artifacts used by this operation.</param>
    /// <param name="projectFiles">The project files used by this operation.</param>
    public static NativeBuildResult Resolve(NativeBuildDefinition definition, string outputDirectory, IReadOnlyDictionary<string, string> artifacts, IReadOnlyDictionary<string, string>? projectFiles = null)
    {
        var outputs = new List<NativeResolvedOutput>(); var destinations = new HashSet<string>(StringComparer.Ordinal);
        foreach (NativeOutput output in definition.Outputs)
        {
            string? path = output.Origin switch
            {
                "Artifact" => artifacts.GetValueOrDefault(output.Include),
                "BuildOutput" => NativePaths.Resolve(GeneratedDirectory(outputDirectory), GeneratedDirectory(outputDirectory), output.Include),
                "Project" => projectFiles is null ? NativePaths.Resolve(definition.RepositoryRoot, Path.GetDirectoryName(definition.ProjectPath)!, output.Include) :
                    projectFiles.GetValueOrDefault(Path.GetRelativePath(definition.RepositoryRoot, NativePaths.Resolve(definition.RepositoryRoot, Path.GetDirectoryName(definition.ProjectPath)!, output.Include)).Replace('\\', '/')),
                _ => throw new InvalidOperationException("Invalid native output origin.")
            };
            bool present = path is not null && File.Exists(path);
            if (output.Required && !present)
            {
                throw new InvalidOperationException("Required native output is missing: " + output.Include);
            }

            foreach (string usage in output.Usage)
            {
                if (!destinations.Add(usage + ":" + output.Destination + ":" + Path.GetFileName(path ?? output.Include)))
                {
                    throw new InvalidOperationException("Native output destination collision.");
                }
            }

            outputs.Add(new(path, output.Origin, output.Usage, output.Destination, present));
        }
        return new(outputs) { Artifacts = artifacts };
    }
    /// <summary>Performs environment for the build operation.</summary>
    /// <param name="definition">The evaluated native producer and consumer declarations.</param>
    /// <param name="outputDirectory">The output directory used by this operation.</param>
    public static IReadOnlyDictionary<string, string?> Environment(NativeBuildDefinition definition, string outputDirectory)
    {
        var values = new Dictionary<string, string?> { ["LUMYTE_NATIVE_OUTPUT"] = GeneratedDirectory(outputDirectory) };
        foreach (NativeEnvironment input in definition.Environment)
        {
            string? value = System.Environment.GetEnvironmentVariable(input.Name);
            if ((value is not null) != input.IsSet || NativePaths.Hash(value ?? "") != input.ValueHash)
            {
                throw new InvalidOperationException("Native environment changed; replan required: " + input.Name);
            }

            values[input.Name] = value;
        }

        if (definition.Options.TryGetValue("ResolvedEnvironment", out string? resolved))
        {
            Dictionary<string, string?> bound = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string?>>(resolved)
                ?? throw new InvalidOperationException("Invalid resolved tool environment.");
            foreach ((string name, string? value) in bound) { values[name] = value; }
        }

        if (definition.Kind == "Cargo" && definition.Options.TryGetValue("RustToolchain", out string? toolchain))
        {
            values["RUSTUP_TOOLCHAIN"] = toolchain;
        }

        if (definition.Kind == "Cargo") { Cargo.CargoEnvironment.Apply(definition, values); }
        return values;
    }
}
