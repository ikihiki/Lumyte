using Fallout.Common;
using Lumyte.Build.Artifacts;
using Lumyte.Build.Planning;
using Lumyte.Build.Stages;

namespace Lumyte.Build;

internal sealed partial class Build
{
    private Target StageParleyManaged => definition => definition.Executes(() => WithPlanCancellationAsync(async token =>
    {
        const string Project = "src/Graphics/Lumyte.Graphics.Text.Parley/Lumyte.Graphics.Text.Parley.csproj";
        (BuildPlan Plan, PlannedAction Root) prepared = await PrepareCachedProjectAsync(Project, null, invocationNoBuild: true, token).ConfigureAwait(false);
        string source = ArtifactPaths.Resolve(RepositoryDirectory, prepared.Root.OutputDirectories[0]);
        string destination = Path.GetFullPath(Output ?? Path.Combine(ArtifactRoot, "text-parley", "managed"), RepositoryDirectory);
        string relative = Path.GetRelativePath(RepositoryDirectory, destination).Replace('\\', '/');
        var stage = new CachedBuildStage("managed-export:parley", [], [relative], new Dictionary<string, string> { ["BuildKey"] = prepared.Root.InputKey }) { ToolDirectories = [source] };
        await new BuildStageCache(RepositoryDirectory, ArtifactCache is null ? null : Path.GetFullPath(ArtifactCache, RepositoryDirectory)).ExecuteAsync(stage, async cancellation =>
        {
            await CreatePlanExecutor().ExecuteAsync(prepared.Plan, [], cancellation).ConfigureAwait(false);
            if (Directory.Exists(destination)) { Directory.Delete(destination, true); }
            foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                string target = Path.Combine(destination, Path.GetRelativePath(source, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target);
                if (!OperatingSystem.IsWindows()) { File.SetUnixFileMode(target, File.GetUnixFileMode(file)); }
            }
        }, token).ConfigureAwait(false);
    }));
}
