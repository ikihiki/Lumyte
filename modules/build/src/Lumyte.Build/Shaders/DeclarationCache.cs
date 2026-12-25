using System.Text.Json;
using Lumyte.Build.Native;
using Lumyte.Build.Stages;

namespace Lumyte.Build.Shaders;

/// <summary>An ordered documentation input with evaluated generator metadata.</summary>
public sealed record DeclarationInput(string Path, string CatalogOnly);

/// <summary>Runs the already-built declaration compiler through the shared stage cache.</summary>
public static class DeclarationCache
{
    /// <summary>Caches a declaration bundle, including its ordered input list and stale-file deletion.</summary>
    public static Task<bool> ExecuteAsync(string root, string dotnet, string compiler, IReadOnlyList<DeclarationInput> inputs,
        string outputDirectory, IReadOnlyList<string> toolDirectories, CancellationToken cancellationToken = default, bool noBuild = false)
    {
        var stage = new CachedBuildStage("documentation-declarations-v1",
            inputs.Select(i => i.Path).Concat(new[] { dotnet, compiler }).ToArray(), [outputDirectory],
            new Dictionary<string, string> { ["Inputs"] = JsonSerializer.Serialize(inputs), ["Compiler"] = compiler, ["Dotnet"] = dotnet })
        {
            ToolDirectories = toolDirectories,
            EnvironmentNames = ["DOTNET_ROOT", "DOTNET_ROLL_FORWARD", "DOTNET_ADDITIONAL_DEPS", "DOTNET_SHARED_STORE", "DOTNET_STARTUP_HOOKS"]
        };
        return new BuildStageCache(root).ExecuteAsync(stage, async token =>
        {
            string output = Path.GetFullPath(outputDirectory, root);
            if (Directory.Exists(output)) { Directory.Delete(output, true); }
            Directory.CreateDirectory(output);
            string list = Path.Combine(output, "declarations.inputs");
            await File.WriteAllLinesAsync(list, inputs.Select(i => Path.GetFullPath(i.Path, root) + "|" + i.CatalogOnly), token).ConfigureAwait(false);
            await NativeProcess.RunAsync(dotnet, [compiler, list, output], root, cancellationToken: token).ConfigureAwait(false);
            // The list is also a nonempty manifest for legitimately empty generated bundles.
        }, cancellationToken, requireCached: noBuild);
    }
}
