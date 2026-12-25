using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;
using Fallout.Common;
using Lumyte.Build.Stages;

namespace Lumyte.Build;

internal sealed partial class Build
{
    [Parameter("Explicit directory containing supplied managed package build outputs; defaults to the project's conventional TargetDir.")]
    public string? PreparedOutputDirectory { get; set; }

    private Task PackPreparedProjectAsync(string project, string staging) => WithPlanCancellationAsync(async token =>
    {
        project = ResolveManagedProject(project);
        string relative = Path.GetRelativePath(RepositoryDirectory, project).Replace('\\', '/');
        string guard = Path.Combine(RepositoryDirectory, "artifacts/build/prebuilt-pack/no-compile.targets");
        Directory.CreateDirectory(Path.GetDirectoryName(guard)!);
        await File.WriteAllTextAsync(guard, """
            <Project><Target Name="RejectPreparedPackageCompilation" BeforeTargets="CoreCompile;BuildLumyteParleyNative;BuildLumyteParleyWasm;BuildLumyteWgpuNative;BuildLumyteUsvgNative;BuildLumyteDirect3D12Native;BuildLumyteCefSupervisor;CompileSlangShaders"><Error Text="Prebuilt packaging forbids managed and native compilation." /></Target></Project>
            """, token).ConfigureAwait(false);
        var environment = new Dictionary<string, string> { ["LUMYTE_PLAN_EXECUTION"] = "1", ["LUMYTE_PLAN_PROJECT"] = project };
        var common = new List<string> { project, "-nologo", "-p:Configuration=" + EscapePreparedPackProperty(Configuration),
            "-p:NoBuild=true", "-p:BuildProjectReferences=false", "-p:LumytePlanExecution=true", "-p:LumyteNativeSkip=true",
            "-p:LumytePlannedProject=" + EscapePreparedPackProperty(project), "-p:CustomBeforeMicrosoftCommonTargets=" + EscapePreparedPackProperty(guard) };
        if (Runtime is not null) { common.Add("-p:RuntimeIdentifier=" + EscapePreparedPackProperty(Runtime)); }
        if (PreparedOutputDirectory is not null)
        {
            common.Add("-p:OutputPath=" + EscapePreparedPackProperty(Path.TrimEndingDirectorySeparator(Path.GetFullPath(PreparedOutputDirectory, RepositoryDirectory)) + Path.DirectorySeparatorChar));
            common.AddRange(["-p:AppendTargetFrameworkToOutputPath=false", "-p:AppendRuntimeIdentifierToOutputPath=false"]);
        }
        JsonElement initial = await EvaluateAsync().ConfigureAwait(false);
        if (Property(initial, "IsPackable").Equals("false", StringComparison.OrdinalIgnoreCase))
        {
            if (Directory.Exists(staging)) { Directory.Delete(staging, true); }
            Directory.CreateDirectory(staging);
            return;
        }
        string target = Path.GetFullPath(Property(initial, "TargetPath"), Path.GetDirectoryName(project)!);
        if (!File.Exists(target)) { throw new FileNotFoundException("Prepared managed assembly is required before prebuilt packing; compilation is forbidden.", target); }
        using (FileStream stream = File.OpenRead(target))
        using (var pe = new PEReader(stream))
        {
            if (!pe.HasMetadata || !pe.GetMetadataReader().IsAssembly) { throw new InvalidDataException("Prepared package input is not a managed assembly: " + target); }
            MetadataReader metadata = pe.GetMetadataReader();
            if (metadata.GetString(metadata.GetAssemblyDefinition().Name) != Property(initial, "AssemblyName"))
            { throw new InvalidDataException("Prepared managed assembly does not match the selected package project."); }
        }
        if (!NoRestore)
        {
            await Execution.ProcessRunner.RunAsync(DotNetExecutable, new[] { "restore" }.Concat(common), RepositoryDirectory, token, environment).ConfigureAwait(false);
        }
        JsonElement evaluated = await EvaluateAsync().ConfigureAwait(false);
        string itemIdentity = Identity(evaluated);
        var files = new HashSet<string>(StringComparer.Ordinal) { project, guard, DotNetExecutable, typeof(Build).Assembly.Location, Path.Combine(Path.GetDirectoryName(project)!, "packages.lock.json") };
        foreach (string name in new[] { "global.json", "Directory.Packages.props", "NuGet.Config", "nuget.config" })
        { files.Add(Path.Combine(RepositoryDirectory, name)); }
        string pp = Path.GetTempFileName();
        try
        {
            await Execution.ProcessRunner.RunAsync(DotNetExecutable, new[] { "msbuild" }.Concat(common).Concat(["-preprocess:" + pp]), RepositoryDirectory, token, environment).ConfigureAwait(false);
            foreach (string line in await File.ReadAllLinesAsync(pp, token).ConfigureAwait(false))
            {
                string path = line.Trim();
                if (Path.IsPathFullyQualified(path) && File.Exists(path) && !Path.GetRelativePath(RepositoryDirectory, path).Replace('\\', '/').Split('/').Any(part => part is "obj" or "bin" or "artifacts")) { files.Add(path); }
            }
        }
        finally { File.Delete(pp); }
        foreach (JsonProperty items in evaluated.GetProperty("Items").EnumerateObject())
        {
            foreach (JsonElement item in items.Value.EnumerateArray())
            {
                if (item.TryGetProperty("FullPath", out JsonElement full) && full.GetString() is { Length: > 0 } path) { files.Add(path); }
            }
        }
        string preparedDirectory = Path.GetDirectoryName(target)!;
        string stageOutput = Path.GetRelativePath(RepositoryDirectory, staging).Replace('\\', '/');
        var stage = new CachedBuildStage("pack-prebuilt:" + relative, files.ToArray(), [stageOutput],
            new Dictionary<string, string> { ["Evaluation"] = itemIdentity, ["Configuration"] = Configuration, ["Runtime"] = Runtime ?? "", ["PreparedTarget"] = target })
        { ToolDirectories = [preparedDirectory] };
        var cache = new BuildStageCache(RepositoryDirectory, ArtifactCache is null ? null : Path.GetFullPath(ArtifactCache, RepositoryDirectory));
        await cache.ExecuteAsync(stage, async _ =>
        {
            if (Directory.Exists(staging)) { Directory.Delete(staging, true); }
            Directory.CreateDirectory(staging);
            await Execution.ProcessRunner.RunAsync(DotNetExecutable, new[] { "pack" }.Concat(common)
                .Concat(["--no-build", "--no-restore", "--output", staging]), RepositoryDirectory, token, environment).ConfigureAwait(false);
            if (Identity(await EvaluateAsync().ConfigureAwait(false)) != itemIdentity) { throw new InvalidDataException("Package declarations changed during prebuilt packing."); }
        }, token).ConfigureAwait(false);

        async Task<JsonElement> EvaluateAsync()
        {
            string output = await Execution.ProcessRunner.RunAsync(DotNetExecutable, new[] { "msbuild" }.Concat(common)
                .Concat(["-getProperty:TargetPath,TargetDir,AssemblyName,IsPackable,TargetFramework,TargetFrameworks,PackageId,PackageVersion,Version,Authors,Description,PackageReadmeFile,PackageLicenseExpression,PackageLicenseFile,RepositoryUrl,RepositoryType,RepositoryCommit,IncludeSymbols,IncludeSource,SymbolPackageFormat,IncludeBuildOutput", "-getItem:None,Content,Compile,LumyteBuildInput"]), RepositoryDirectory, token, environment).ConfigureAwait(false);
            using var document = JsonDocument.Parse(output);
            return document.RootElement.Clone();
        }
        static string Property(JsonElement data, string name) => data.GetProperty("Properties").GetProperty(name).GetString() ?? "";
        static string Identity(JsonElement data) => JsonSerializer.Serialize(new
        {
            Properties = data.GetProperty("Properties"),
            Items = data.GetProperty("Items").EnumerateObject().Select(group => new
            {
                group.Name,
                Values = group.Value.EnumerateArray().Select(item => new[] { "Identity", "Pack", "PackagePath", "TargetPath", "CopyToOutputDirectory" }
                    .Select(name => item.TryGetProperty(name, out JsonElement value) ? name + "=" + value.GetString() : name + "=").ToArray())
            })
        });
    });

    private static string EscapePreparedPackProperty(string value) => value.Replace("%", "%25", StringComparison.Ordinal).Replace(";", "%3B", StringComparison.Ordinal).Replace(",", "%2C", StringComparison.Ordinal);
}
