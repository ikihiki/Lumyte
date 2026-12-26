using System.Text.Json;
using Fallout.Common;
using Lumyte.Build.Native;
using Lumyte.Build.Stages;

namespace Lumyte.Build;

internal sealed partial class Build
{
    [Parameter("Evaluated shader bundle NativeBuildDefinition JSON; never unevaluated project XML.")]
    public string? ShaderManifest { get; set; }

    private Target ShaderCached => definition => definition.Executes(async () =>
    {
        if (ShaderManifest is null) { throw new InvalidOperationException("ShaderManifest is required."); }
        NativeBuildDefinition bundle = JsonSerializer.Deserialize<NativeBuildDefinition>(await File.ReadAllTextAsync(ShaderManifest).ConfigureAwait(false))
            ?? throw new InvalidDataException("Invalid shader manifest.");
        if (!bundle.Options.TryGetValue("ShaderToolAssembly", out string? tool) || !File.Exists(tool))
        { throw new InvalidOperationException("Direct ShaderCached requires an explicit already-built ShaderToolAssembly."); }
        string output = Path.GetRelativePath(RepositoryDirectory, NativeBuildWorker.GetOutputDirectory(bundle)).Replace('\\', '/');
        var stage = new CachedBuildStage("shader-bundle-v1",
            NativeBuildWorker.CollectInputFiles(bundle).Concat(new[] { bundle.Options["ShaderToolAssembly"] }).ToArray(), [output], bundle.Options)
        {
            ToolDirectories = (JsonSerializer.Deserialize<string[]>(bundle.Options["ToolInputs"]) ?? []).Where(Directory.Exists).ToArray(),
            EnvironmentNames = ["PATH", "LD_LIBRARY_PATH", "DYLD_LIBRARY_PATH", "SLANG_PATH", "DOTNET_ROOT", "DOTNET_STARTUP_HOOKS"]
        };
        await new BuildStageCache(RepositoryDirectory).ExecuteAsync(stage, async token =>
        {
            await new NativeBuildWorker().RunAsync(bundle, token).ConfigureAwait(false);
        }, requireCached: NoBuild).ConfigureAwait(false);
    });
}
