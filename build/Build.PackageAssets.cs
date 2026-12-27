using Fallout.Common;
using Lumyte.Build.Execution;
using Lumyte.Build.Planning;

namespace Lumyte.Build;

internal sealed partial class Build
{
    private Target StagePackageAssets => definition => definition.Executes(() => WithPlanCancellationAsync(async token =>
    {
        if (Project is null) { throw new ArgumentException("StagePackageAssets requires --project."); }
        (BuildPlan Plan, PlannedAction Root) prepared = await PrepareCachedProjectAsync(Project, RunProperties, invocationNoBuild: true, token).ConfigureAwait(false);
        (IReadOnlyList<string> Arguments, IReadOnlyDictionary<string, string> Environment) invocation = await new MSBuildWorker(RepositoryDirectory, DotNetExecutable)
            .PrepareInvocationAsync(prepared.Plan, prepared.Root, token).ConfigureAwait(false);
        string guard = Path.Combine(RepositoryDirectory, "artifacts/build/package-assets/no-compile.targets");
        Directory.CreateDirectory(Path.GetDirectoryName(guard)!);
        await File.WriteAllTextAsync(guard, """
            <Project><Target Name="RejectPackageAssetCompilation" BeforeTargets="CoreCompile;BuildLumyteDeclaredNative;CompileSlangShaders"><Error Text="Package asset staging forbids managed and native compilation." /></Target></Project>
            """, token).ConfigureAwait(false);
        await CreatePlanExecutor().ExecuteAsync(prepared.Plan, [], token).ConfigureAwait(false);
        await Execution.ProcessRunner.RunAsync(DotNetExecutable, new[] { "msbuild" }.Concat(invocation.Arguments)
            .Concat(["-nologo", "-target:StagePackageAssets", "-p:NoBuild=true", MSBuildWorker.PropertyArgument("CustomAfterMicrosoftCommonTargets", guard)]),
            RepositoryDirectory, token, invocation.Environment).ConfigureAwait(false);
        await CreatePlanExecutor().ExecuteAsync(prepared.Plan, [], token).ConfigureAwait(false);
    }));
}
