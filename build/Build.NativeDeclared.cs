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

    [Parameter("Explicit MSBuild properties for standalone declaration evaluation, as a JSON object.")]
    public string? NativePropertiesJson { get; set; }

    [Parameter("Invocation-private snapshot of the caller's evaluated tool declarations.")]
    public string? NativeDeclarationsFile { get; set; }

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

        if (Output is not null) { throw new ArgumentException("Native uses declared output placement; use --native-items-file to export its resolved artifact paths instead of --output."); }
        string project = NativeProjectScope.CanonicalProject(RepositoryDirectory, NativeProject);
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

            if (NativePrepared || NoBuild)
            {
                saved = saved with
                {
                    MissingArtifacts = MissingArtifactPolicy.RequirePrebuilt,
                    Actions = saved.Actions.Select(action => action.Id == authorized.Id ? action with { Affected = false } : action).ToImmutableArray()
                };
            }
            await CreatePlanExecutor().ExecuteAsync(saved, [authorized.Id], token).ConfigureAwait(false);
        }
        else
        {
            ImmutableArray<PlannedAction>.Builder actions = ImmutableArray.CreateBuilder<PlannedAction>();
            foreach (NativeBuildDefinition native in definitions)
            {
                string key = NativeBuildWorker.GetInputKey(native);
                string output = Path.GetRelativePath(RepositoryDirectory, NativeBuildWorker.GetOutputDirectory(native)).Replace('\\', '/');
                actions.Add(new("native:" + key, ActionKind.Build, relativeProject, native.Configuration + "|" + native.RuntimeIdentifier, key, [], ["Direct project native build"])
                {
                    Worker = native.Kind,
                    Affected = !(NativePrepared || NoBuild),
                    OutputDirectories = [output],
                    Payload = JsonSerializer.Serialize(native),
                });
            }

            RepositoryState state = await new Hosting.GitBuildSource(RepositoryDirectory).ReadStateAsync(token).ConfigureAwait(false);
            ImmutableArray<InputFile> inputs = Fingerprint.Capture(RepositoryDirectory,
                ModuleCatalog.Files(RepositoryDirectory, "*").Concat(state.Inventory.Where(path => !ModuleCatalog.Excluded(path))));
            string head = state.HeadCommit;

            var directPlan = new BuildPlan(1, head, head, Fingerprint.Compute(inputs), actions.DistinctBy(action => action.Id).ToImmutableArray())
            {
                RepositoryRoot = RepositoryDirectory,
                Configuration = Configuration,
                Runtime = Runtime,
                MissingArtifacts = NativePrepared || NoBuild ? MissingArtifactPolicy.RequirePrebuilt : MissingArtifactPolicy.BuildMissing,
                Inputs = inputs,
            };
            await CreatePlanExecutor().ExecuteAsync(directPlan, directPlan.Actions.Select(action => action.Id).ToImmutableArray(), token).ConfigureAwait(false);
        }

        NativeBuildResult[] results = definitions.Select(NativeBuildWorker.ReadResult).ToArray();
        if (NativeItemsFile is not null)
        {
            string outputFile = Path.GetFullPath(NativeItemsFile, Path.GetDirectoryName(project)!);
            NativeOutputProjectWriter.Write(outputFile, results, definitions.Select(native => native.RuntimeIdentifier).Distinct(StringComparer.Ordinal).Single(), definitions);
        }

        Console.WriteLine($"Resolved {results.Sum(result => result.Outputs.Count)} native outputs for {relativeProject}.");
    }));

    private async Task<IReadOnlyList<NativeBuildDefinition>> ReadNativeDefinitionsAsync(string project, CancellationToken token)
    {
        string[] itemTypes = ["LumyteCargoBuild", "LumyteCMakeBuild", "LumytePythonBuild", "LumyteNativeInput", "LumyteNativeEnvironment", "LumyteNativeOutput"];
        var items = new List<EvaluatedNativeItem>();
        string? runtime;
        bool linkConsumer;
        if (NativeDeclarationsFile is not null)
        {
            string file = Path.GetFullPath(NativeDeclarationsFile, Path.GetDirectoryName(project)!);
            if (new FileInfo(file).Length > 8 * 1024 * 1024) { throw new InvalidDataException("Native declaration snapshot is too large."); }
            using var snapshot = JsonDocument.Parse(await File.ReadAllTextAsync(file, token).ConfigureAwait(false));
            JsonElement data = snapshot.RootElement;
            if (data.GetProperty("SchemaVersion").GetInt32() != 1 || !Path.GetFullPath(data.GetProperty("Project").GetString()!).Equals(project, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)
                || data.GetProperty("Configuration").GetString() != Configuration)
            { throw new InvalidDataException("Native declaration snapshot does not match the selected project/configuration."); }
            runtime = data.GetProperty("RuntimeIdentifier").GetString() is { Length: > 0 } selected ? selected : null;
            if (Runtime is not null && Runtime != runtime) { throw new InvalidDataException("Native declaration snapshot runtime differs from the invocation."); }
            linkConsumer = data.GetProperty("HasLinkConsumer").GetBoolean();
            items.AddRange(data.GetProperty("Items").Deserialize<EvaluatedNativeItem[]>() ?? throw new InvalidDataException("Empty native declaration snapshot."));
        }
        else
        {
            var arguments = new List<string> { "msbuild", project, "-nologo", "-p:Configuration=" + Configuration,
                "-p:NETCoreSdkRuntimeIdentifier=" + RuntimeInformation.RuntimeIdentifier,
                "-getProperty:RuntimeIdentifier,PublishAot,WasmBuildNative", "-getItem:" + string.Join(',', itemTypes) };
            if (Runtime is not null) { arguments.Add("-p:RuntimeIdentifier=" + Runtime); }
            if (NativePropertiesJson is not null)
            {
                foreach ((string name, string value) in JsonSerializer.Deserialize<Dictionary<string, string>>(NativePropertiesJson) ?? throw new InvalidDataException("Native properties must be a JSON object."))
                {
                    if (string.IsNullOrEmpty(name) || name.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not '_' and not '.')
                        || new[] { "Configuration", "RuntimeIdentifier", "NoBuild", "LumyteNativeSkip", "LumytePlanExecution" }.Contains(name, StringComparer.OrdinalIgnoreCase))
                    { throw new InvalidDataException("Reserved or invalid native evaluation property: " + name); }
                    arguments.Add(Execution.MSBuildWorker.PropertyArgument(name, value));
                }
            }
            string evaluated = await EngineProcess.RunAsync(DotNetExecutable, arguments, RepositoryDirectory, token).ConfigureAwait(false);
            using var document = JsonDocument.Parse(evaluated);
            foreach (string itemType in itemTypes)
            {
                foreach (JsonElement item in document.RootElement.GetProperty("Items").GetProperty(itemType).EnumerateArray())
                {
                    items.Add(new(itemType, item.GetProperty("Identity").GetString()!, item.EnumerateObject()
                        .Where(property => property.Name != "Identity")
                        .ToDictionary(property => property.Name, property => property.Value.GetString() ?? string.Empty, StringComparer.Ordinal)));
                }
            }
            runtime = document.RootElement.GetProperty("Properties").GetProperty("RuntimeIdentifier").GetString() is { Length: > 0 } selected ? selected : null;
            linkConsumer = new[] { "PublishAot", "WasmBuildNative" }.Any(name => document.RootElement.GetProperty("Properties").GetProperty(name).GetString()?.Equals("true", StringComparison.OrdinalIgnoreCase) == true);
        }
        IReadOnlyList<NativeBuildDefinition> declarations = NativeDeclarationReader.Read(RepositoryDirectory, project, Configuration, runtime, items, linkConsumer);
        return await new RepositoryBuildAdapters(RepositoryDirectory, DotNetExecutable, NoBuild || NativePrepared)
            .ResolveDeclaredAsync(declarations, token).ConfigureAwait(false);
    }
}
