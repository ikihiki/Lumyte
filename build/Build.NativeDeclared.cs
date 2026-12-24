using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Text.Json;
using Fallout.Common;
using Lumyte.Build.Modules;
using Lumyte.Build.Native;
using Lumyte.Build.Planning;
using EngineProcess = Lumyte.Build.Execution.ProcessRunner;

namespace Lumyte.Build;

internal sealed partial class Build
{
    [Parameter("Project containing evaluated native build declarations.")]
    public string? NativeProject { get; set; }

    [Parameter("Optional native definition ID within the declaring project.")]
    public string? NativeDefinition { get; set; }

    [Parameter("Generated SDK-free project returning resolved native output items.")]
    public string? NativeItemsFile { get; set; }

    [Parameter("Use already prepared native outputs; never run a native compiler.")]
    public bool NativePrepared { get; set; }

    [Parameter("Exact native action ID authorized by a saved build plan.")]
    public string? ActionId { get; set; }

    private Target NativeDeclared => definition => definition.Executes(() => WithPlanCancellationAsync(async token =>
    {
        if (string.IsNullOrWhiteSpace(NativeProject))
        {
            throw new ArgumentException("NativeDeclared requires --native-project.");
        }

        string project = Path.GetFullPath(NativeProject, RepositoryDirectory);
        string relativeProject = Path.GetRelativePath(RepositoryDirectory, project).Replace('\\', '/');
        if (relativeProject.StartsWith("../", StringComparison.Ordinal) || Path.IsPathRooted(relativeProject))
        {
            throw new ArgumentException("Native project is outside the repository root.");
        }

        IReadOnlyList<NativeBuildDefinition> definitions = await ReadNativeDefinitionsAsync(project, token).ConfigureAwait(false);
        if (NativeDefinition is not null)
        {
            definitions = definitions.Where(item => item.Id == NativeDefinition).ToArray();
        }

        if (definitions.Count == 0)
        {
            throw new InvalidOperationException("No matching native definitions.");
        }

        if (BuildPlanFile is not null)
        {
            if (ActionId is null)
            {
                throw new ArgumentException("A native plan invocation requires --action-id.");
            }

            BuildPlan saved = JsonSerializer.Deserialize<BuildPlan>(await File.ReadAllTextAsync(Path.GetFullPath(BuildPlanFile, RepositoryDirectory), token).ConfigureAwait(false), _planJson)
                ?? throw new InvalidDataException("Empty native build plan.");
            PlannedAction authorized = saved.Actions.Single(action => action.Id == ActionId);
            if (authorized.Worker == "MSBuild" || authorized.ProjectPath != relativeProject)
            {
                throw new InvalidOperationException("The requested native action does not authorize this project.");
            }

            definitions = definitions.Where(native => NativeBuildWorker.GetInputKey(native) == authorized.InputKey).ToArray();
            if (definitions.Count != 1)
            {
                throw new InvalidOperationException("The native definition does not match the exact action authorized by the saved plan.");
            }

            if (!NativePrepared)
            {
                await CreatePlanExecutor().ExecuteAsync(saved, [authorized.Id], token).ConfigureAwait(false);
            }
        }
        else if (!NativePrepared)
        {
            ImmutableArray<PlannedAction>.Builder actions = ImmutableArray.CreateBuilder<PlannedAction>();
            foreach (NativeBuildDefinition native in definitions)
            {
                string key = NativeBuildWorker.GetInputKey(native);
                string output = Path.GetRelativePath(RepositoryDirectory, NativeBuildWorker.GetOutputDirectory(native)).Replace('\\', '/');
                actions.Add(new("native:" + key, ActionKind.Build, relativeProject, native.Configuration + "|" + native.RuntimeIdentifier, key, [], ["Direct project native build"])
                {
                    Worker = native.Kind,
                    OutputDirectories = [output],
                    Payload = JsonSerializer.Serialize(native),
                });
            }

            ImmutableArray<InputFile> inputs = Fingerprint.Capture(RepositoryDirectory, ModuleCatalog.Files(RepositoryDirectory, "*"));
            string head = string.Empty;
            if (Directory.Exists(Path.Combine(RepositoryDirectory, ".git")) || File.Exists(Path.Combine(RepositoryDirectory, ".git")))
            {
                head = (await EngineProcess.RunAsync("git", ["rev-parse", "HEAD"], RepositoryDirectory, token).ConfigureAwait(false)).Trim();
            }

            var directPlan = new BuildPlan(1, head, head, Fingerprint.Compute(inputs), actions.DistinctBy(action => action.Id).ToImmutableArray())
            {
                RepositoryRoot = RepositoryDirectory,
                Configuration = Configuration,
                Runtime = Runtime,
                Inputs = inputs,
            };
            await CreatePlanExecutor().ExecuteAsync(directPlan, directPlan.Actions.Select(action => action.Id).ToImmutableArray(), token).ConfigureAwait(false);
        }

        NativeBuildResult[] results = definitions.Select(NativeBuildWorker.ReadResult).ToArray();
        if (NativeItemsFile is not null)
        {
            string outputFile = Path.GetFullPath(NativeItemsFile, Path.GetDirectoryName(project)!);
            NativeOutputProjectWriter.Write(outputFile, results, Runtime ?? RuntimeInformation.RuntimeIdentifier);
        }

        Console.WriteLine($"Resolved {results.Sum(result => result.Outputs.Count)} native outputs for {relativeProject}.");
    }));

    private async Task<IReadOnlyList<NativeBuildDefinition>> ReadNativeDefinitionsAsync(string project, CancellationToken token)
    {
        string[] itemTypes = ["LumyteCargoBuild", "LumyteCMakeBuild", "LumyteNativeInput", "LumyteNativeEnvironment", "LumyteNativeOutput"];
        string[] arguments = ["msbuild", project, "-nologo", "-p:Configuration=" + Configuration,
            "-p:RuntimeIdentifier=" + (Runtime ?? string.Empty), "-getProperty:PublishAot", "-getItem:" + string.Join(',', itemTypes)];
        string evaluated = await EngineProcess.RunAsync(DotNetExecutable, arguments, RepositoryDirectory, token).ConfigureAwait(false);
        using var document = JsonDocument.Parse(evaluated);
        var items = new List<EvaluatedNativeItem>();
        foreach (string itemType in itemTypes)
        {
            foreach (JsonElement item in document.RootElement.GetProperty("Items").GetProperty(itemType).EnumerateArray())
            {
                items.Add(new(itemType, item.GetProperty("Identity").GetString()!, item.EnumerateObject()
                    .Where(property => property.Name != "Identity")
                    .ToDictionary(property => property.Name, property => property.Value.GetString() ?? string.Empty, StringComparer.Ordinal)));
            }
        }

        bool linkConsumer = document.RootElement.GetProperty("Properties").GetProperty("PublishAot").GetString() == "true";
        return NativeDeclarationReader.Read(RepositoryDirectory, project, Configuration, Runtime, items, linkConsumer);
    }
}
