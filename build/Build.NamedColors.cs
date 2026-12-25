using System.Collections.Immutable;
using Fallout.Common;
using Lumyte.Build.Artifacts;
using Lumyte.Build.Native;
using Lumyte.Build.Planning;
using Lumyte.Build.Stages;

namespace Lumyte.Build;

internal sealed partial class Build
{
    private Target GenerateNamedColors => definition => definition.Executes(() => RunNamedColorsAsync(false));
    private Target VerifyNamedColors => definition => definition.Executes(() => RunNamedColorsAsync(true));

    private Task RunNamedColorsAsync(bool verify) => WithPlanCancellationAsync(async token =>
    {
        const string Tool = "tools/colors/Lumyte.NamedColors.Generator/Lumyte.NamedColors.Generator.csproj";
        const string GeneratorDirectory = "tools/colors/Lumyte.NamedColors.Generator";
        const string ColorDirectory = "src/Core/Lumyte.Mathematics/Colors";
        var request = new PlanningRequest("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing)
        {
            BuildAll = true,
            Roots = [Tool],
            Configuration = Configuration,
            NoRestore = NoRestore,
            IsolateVariantOutputs = true,
        };
        BuildPlan plan = await new BuildPlanner(RepositoryDirectory, DotNetExecutable, new Hosting.GitBuildSource(RepositoryDirectory),
            new RepositoryBuildAdapters(RepositoryDirectory, DotNetExecutable)).CreateAsync(request, token).ConfigureAwait(false);
        if (NoBuild)
        {
            plan = plan with
            {
                MissingArtifacts = MissingArtifactPolicy.RequirePrebuilt,
                Actions = plan.Actions.Select(action => action with { Affected = false }).ToImmutableArray(),
            };
        }
        await CreatePlanExecutor().ExecuteAsync(plan, plan.Actions.Where(action => action.Kind == ActionKind.Build).Select(action => action.Id).ToImmutableArray(), token).ConfigureAwait(false);
        PlannedAction producer = plan.Actions.Single(action => action.Kind == ActionKind.Build && action.ProjectPath == Tool);
        string assembly = producer.OutputDirectories.Select(directory => Path.Combine(RepositoryDirectory, directory, "Lumyte.NamedColors.Generator.dll"))
            .FirstOrDefault(File.Exists) ?? throw new FileNotFoundException("Prepared named-color generator is missing.");
        if (verify)
        {
            // Verification always runs against the actual tracked outputs; no earlier success is reused.
            await NativeProcess.RunAsync(DotNetExecutable, [assembly, "--verify"], RepositoryDirectory, cancellationToken: token).ConfigureAwait(false);
            return;
        }
        const string Bundle = "artifacts/build/named-colors/generated";
        string work = ArtifactPaths.Resolve(RepositoryDirectory, Bundle);
        string[] inputNames = ["CanonicalColors.json", "LinearReference.json"];
        var stage = new CachedBuildStage("named-colors-v1",
            inputNames.Select(name => Path.Combine(RepositoryDirectory, GeneratorDirectory, name)).ToArray(), [Bundle],
            new Dictionary<string, string> { ["ToolBuildKey"] = producer.InputKey, ["Configuration"] = Configuration, ["Sdk"] = plan.ToolchainFingerprint })
        {
            ToolDirectories = [Path.GetDirectoryName(assembly)!],
            EnvironmentNames = ["DOTNET_ROOT", "DOTNET_ROLL_FORWARD", "DOTNET_ADDITIONAL_DEPS", "DOTNET_STARTUP_HOOKS"],
        };
        var cache = new BuildStageCache(RepositoryDirectory, ArtifactCache is null ? null : Path.GetFullPath(ArtifactCache, RepositoryDirectory));
        await cache.ExecuteAsync(stage, async cancellation =>
        {
            if (Directory.Exists(work)) { Directory.Delete(work, true); }
            string stagedInputs = Path.Combine(work, GeneratorDirectory);
            Directory.CreateDirectory(stagedInputs);
            foreach (string name in inputNames) { File.Copy(Path.Combine(RepositoryDirectory, GeneratorDirectory, name), Path.Combine(stagedInputs, name)); }
            await NativeProcess.RunAsync(DotNetExecutable, [assembly], work, cancellationToken: cancellation).ConfigureAwait(false);
        }, token, requireCached: NoBuild).ConfigureAwait(false);

        string generated = Path.Combine(work, ColorDirectory, "NamedColors");
        string[] generatedFiles = Directory.GetFiles(generated, "*.g.cs").Select(path => Path.GetFileName(path)!).ToArray();
        string destination = Path.Combine(RepositoryDirectory, ColorDirectory, "NamedColors");
        Directory.CreateDirectory(destination);
        foreach (string existing in Directory.GetFiles(destination, "*.g.cs"))
        {
            if (!generatedFiles.Contains(Path.GetFileName(existing), StringComparer.Ordinal))
            {
                throw new InvalidDataException("Unexpected generated source: " + existing);
            }
        }
        foreach (string filename in generatedFiles) { CopyGenerated(ColorDirectory + "/NamedColors/" + filename); }
        CopyGenerated(ColorDirectory + "/NamedColorCatalog.g.cs");
        CopyGenerated(GeneratorDirectory + "/ReceiverMatrix.csv");
        void CopyGenerated(string relative)
        {
            string source = ArtifactPaths.Resolve(work, relative);
            string target = ArtifactPaths.Resolve(RepositoryDirectory, relative);
            if (File.Exists(target) && ArtifactPaths.Hash(source) == ArtifactPaths.Hash(target)) { return; }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            string temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try { File.Copy(source, temporary); File.Move(temporary, target, true); }
            finally { if (File.Exists(temporary)) { File.Delete(temporary); } }
        }
    });
}
