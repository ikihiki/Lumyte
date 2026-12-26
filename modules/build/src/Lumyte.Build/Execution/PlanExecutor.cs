using System.Collections.Immutable;
using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Lumyte.Build.Artifacts;
using Lumyte.Build.Planning;

namespace Lumyte.Build.Execution;

/// <summary>Executes one action already authorized by a validated build plan.</summary>
public interface IBuildActionWorker
{
    /// <summary>Performs execute asynchronously, observing cancellation.</summary>
    /// <param name="plan">The validated immutable build plan.</param>
    /// <param name="action">The authorized action to execute or inspect.</param>
    /// <param name="cancellationToken">The cancellation request for this operation.</param>
    Task ExecuteAsync(BuildPlan plan, PlannedAction action, CancellationToken cancellationToken);
}

/// <summary>Prepares machine-local restore state without compiling a cached project.</summary>
public interface IBuildPreparationWorker
{
    /// <summary>Restores SDK/NuGet state for an already verified managed artifact.</summary>
    /// <param name="plan">The authorized build plan.</param>
    /// <param name="action">The cached managed build action.</param>
    /// <param name="cancellationToken">The cancellation request.</param>
    Task RestoreAsync(BuildPlan plan, PlannedAction action, CancellationToken cancellationToken);
}

/// <summary>Validates immutable inputs and executes only the requested action identifiers.</summary>
public sealed class PlanExecutor : IPlanExecutor
{
    readonly string _root;
    readonly ArtifactStore _store;
    readonly CommitArtifactCatalog _catalog;
    readonly IBuildActionWorker _worker;
    readonly IBuildActionWorker? _nativeWorker;
    readonly string _dotnet;
    readonly IRepositorySource? _source;
    readonly int _maxBuildParallelism;
    /// <summary>Performs plan executor for the build operation.</summary>
    /// <param name="root">The repository root used to resolve and validate paths.</param>
    /// <param name="cacheRoot">The cache root used by this operation.</param>
    /// <param name="dotnetPath">The selected dotnet executable for the pinned SDK.</param>
    /// <param name="worker">The worker used by this operation.</param>
    /// <param name="nativeWorker">The native worker used by this operation.</param>
    /// <param name="source">The repository source used for pre-execution validation.</param>
    /// <param name="maxBuildParallelism">Maximum independent managed builds; native actions and tests remain serial.</param>
    public PlanExecutor(string root, string? cacheRoot = null, string dotnetPath = "dotnet", IBuildActionWorker? worker = null, IBuildActionWorker? nativeWorker = null, IRepositorySource? source = null, int maxBuildParallelism = 1)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxBuildParallelism, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxBuildParallelism, 32);
        _maxBuildParallelism = maxBuildParallelism;
        _root = Path.GetFullPath(root); _store = new(_root, cacheRoot); _dotnet = dotnetPath;
        _catalog = new(cacheRoot ?? Path.Combine(_root, "artifacts/build/cache"));
        _worker = worker ?? new MSBuildWorker(_root, dotnetPath); _nativeWorker = nativeWorker; _source = source;
    }
    /// <summary>Performs execute asynchronously, observing cancellation.</summary>
    /// <param name="plan">The validated immutable build plan.</param>
    /// <param name="requestedActionIds">The exact action identifiers allowed to execute.</param>
    /// <param name="cancellationToken">The cancellation request for this operation.</param>
    public async Task ExecuteAsync(BuildPlan plan, ImmutableArray<string> requestedActionIds, CancellationToken cancellationToken)
    {
        try { await ExecuteCoreAsync(plan, requestedActionIds, cancellationToken).ConfigureAwait(false); }
        catch
        {
            PlannedReferences.Invalidate(plan);
            throw;
        }
    }

    private async Task ExecuteCoreAsync(BuildPlan plan, ImmutableArray<string> requestedActionIds, CancellationToken cancellationToken)
    {
        // Legacy serialized plans with real commit identities also require source validation.
        bool commitIdentity = plan.HeadCommit.Length is 40 or 64 && plan.HeadCommit.All(Uri.IsHexDigit);
        if (_source is null && (plan.RequiresSourceValidation || commitIdentity))
        {
            throw new InvalidOperationException("A repository source is required to validate this plan");
        }

        if (Fingerprint.Compute(plan.Inputs) != plan.InputFingerprint)
        {
            throw new InvalidDataException("Plan fingerprint mismatch");
        }

        if (plan.SchemaVersion != 1)
        {
            throw new InvalidDataException("Unsupported plan schema");
        }

        if (plan.RepositoryRoot.Length != 0 && Path.GetFullPath(plan.RepositoryRoot) != _root)
        {
            throw new InvalidDataException("Repository root changed");
        }

        var actions = new Dictionary<string, PlannedAction>(StringComparer.Ordinal);
        foreach (PlannedAction a in plan.Actions)
        {
            if (string.IsNullOrWhiteSpace(a.Id) || !actions.TryAdd(a.Id, a))
            {
                throw new InvalidDataException("Duplicate or empty action ID");
            }

            if (a.DeploymentPrerequisiteIds.IsDefault || a.DeploymentPrerequisiteIds.Any(id => !a.PrerequisiteIds.Contains(id, StringComparer.Ordinal)))
            { throw new InvalidDataException("Deployment prerequisites must be declared build prerequisites."); }

            if (!Enum.IsDefined(a.Kind))
            {
                throw new InvalidDataException("Invalid action kind");
            }

            ArtifactPaths.ValidateHash(a.InputKey); ArtifactPaths.Resolve(_root, a.ProjectPath);
            foreach (string d in a.OutputDirectories)
            {
                string outputPath = ArtifactPaths.Resolve(_root, d);
                foreach (Assembly? assembly in new[] { System.Reflection.Assembly.GetEntryAssembly(), typeof(PlanExecutor).Assembly })
                {
                    if (assembly == null || string.IsNullOrEmpty(assembly.Location))
                    {
                        continue;
                    }

                    string loadedPath = Path.GetFullPath(assembly.Location);
                    StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                    if (loadedPath.Equals(outputPath, comparison) || loadedPath.StartsWith(Path.TrimEndingDirectorySeparator(outputPath) + Path.DirectorySeparatorChar, comparison))
                    {
                        throw new InvalidDataException("Output directory contains a running build assembly: " + d);
                    }
                }
                string[] parts = d.Split('/');
                if (parts.Contains(".git") || !(d.StartsWith("artifacts/", StringComparison.Ordinal) || parts.Contains("bin") || (parts.Contains("obj") && parts.Length > Array.IndexOf(parts, "obj") + 1)))
                {
                    throw new InvalidDataException("Not an isolated output directory: " + d);
                }

                if (plan.Inputs.Any(i => i.Path == d || i.Path.StartsWith(d + "/", StringComparison.Ordinal)))
                {
                    throw new InvalidDataException("Output directory contains plan inputs: " + a.Id + " -> " + d + "; input: " + plan.Inputs.First(i => i.Path == d || i.Path.StartsWith(d + "/", StringComparison.Ordinal)).Path);
                }
            }
            if (a.Kind != ActionKind.Verify && a.OutputDirectories.IsEmpty)
            {
                throw new InvalidDataException("Outputs must be declared");
            }
        }
        var visited = new HashSet<string>(); var visiting = new HashSet<string>(); var order = new List<PlannedAction>();
        void Visit(string id)
        {
            if (!actions.TryGetValue(id, out PlannedAction? a))
            {
                throw new InvalidDataException($"Missing prerequisite ID: {id}");
            }

            if (visited.Contains(id))
            {
                return;
            }

            if (!visiting.Add(id))
            {
                throw new InvalidDataException("Cyclic action graph");
            }

            foreach (string dependency in a.PrerequisiteIds)
            {
                Visit(dependency);
            }

            visiting.Remove(id); visited.Add(id); order.Add(a);
        }
        foreach (string id in actions.Keys)
        {
            Visit(id);
        }

        var selected = requestedActionIds.ToHashSet(StringComparer.Ordinal);
        if (selected.Count != requestedActionIds.Length || selected.Any(id => !actions.ContainsKey(id)))
        {
            throw new InvalidDataException("Unknown or duplicate requested ID");
        }

        async Task ValidateCurrentInputsAsync()
        {
            foreach (InputFile input in plan.Inputs)
            {
                string path = ArtifactPaths.Resolve(_root, input.Path);
                string? actual = File.Exists(path) ? ArtifactPaths.Hash(path) : null;
                if (actual != input.ContentHash)
                {
                    throw new InvalidDataException($"Stale plan input: {input.Path}; replan required");
                }
            }
            if (plan.ToolchainFingerprint.Length != 0)
            {
                string version = (await ProcessRunner.RunAsync(_dotnet, ["--version"], _root, cancellationToken)).Trim();
                if (version != plan.ToolchainFingerprint)
                {
                    throw new InvalidDataException("Toolchain changed; replan required");
                }
            }
            foreach (InputFile input in plan.ToolchainInputs)
            {
                if (!Path.IsPathFullyQualified(input.Path)) { throw new InvalidDataException("Toolchain inputs require absolute paths."); }
                if (Fingerprint.Capture(_root, [input.Path])[0].ContentHash != input.ContentHash)
                { throw new InvalidDataException("Toolchain input changed; replan required: " + input.Path); }
            }
            if (_source is not null)
            {
                RepositoryState state = await _source.ReadStateAsync(cancellationToken);
                // Manual native plans may have no commit identity, but source-backed plans must have one.
                if (state.HeadCommit != plan.HeadCommit || (plan.RequiresSourceValidation && string.IsNullOrWhiteSpace(state.HeadCommit)))
                {
                    throw new InvalidDataException("Repository HEAD changed; replan required");
                }
                if (state.Inventory.IsDefault)
                {
                    throw new InvalidDataException("Invalid repository source inventory");
                }
                var known = plan.Inputs.Select(i => i.Path).ToHashSet(StringComparer.Ordinal);
                foreach (string path in state.Inventory)
                {
                    BuildPlanner.ValidateSourcePath(path);
                    if (!Lumyte.Build.Modules.ModuleCatalog.Excluded(path) && !known.Contains(path) && !plan.Actions.Any(a => a.OutputDirectories.Any(d => path.StartsWith(d + "/", StringComparison.Ordinal))))
                    {
                        throw new InvalidDataException("New or undeclared repository input; replan required: " + path);
                    }
                }
            }
            // Native tool and environment identities must be revalidated even when artifacts are cached.
            foreach (PlannedAction action in plan.Actions.Where(action => action.Worker is "Cargo" or "CMake" or "Python" or "Command"))
            {
                if (action.Payload is null && _nativeWorker is null) { throw new NotSupportedException("No native worker registered for " + action.Worker); }
                Native.NativeBuildDefinition definition = JsonSerializer.Deserialize<Native.NativeBuildDefinition>(action.Payload ?? throw new InvalidDataException("Native payload missing")) ?? throw new InvalidDataException("Invalid native payload");
                definition = Native.NativeBuildWorker.Rebase(definition, _root);
                _ = Native.NativeOutputResolver.Environment(definition, _root);
                if (Native.NativeBuildWorker.GetInputKey(definition) != action.InputKey) { throw new InvalidDataException("Native tool/input changed; replan required"); }
            }
        }
        await ValidateCurrentInputsAsync();
        string planId = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(plan))));
        using IDisposable exclusion = await _store.AcquireAsync(cancellationToken);
        await ValidateCurrentInputsAsync();
        PlannedReferences.MarkValidated(plan);
        ImmutableArray<string> history = commitIdentity
            ? _source is IRepositoryHistory repositoryHistory
                ? await repositoryHistory.ReadHistoryAsync(plan.HeadCommit, cancellationToken).ConfigureAwait(false)
                : [plan.HeadCommit]
            : [];

        // All external prerequisites are checked before any requested action runs.
        foreach (PlannedAction? a in order.Where(a => selected.Contains(a.Id)))
        {
            foreach (string? id in a.PrerequisiteIds.Where(id => !selected.Contains(id)))
            {
                if (actions[id].Kind == ActionKind.Verify || !_store.HasReceipt(planId, actions[id]))
                {
                    throw new InvalidOperationException($"Prerequisite not completed with matching outputs: {id}");
                }
            }
        }

        using var executionCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cancellationToken = executionCancellation.Token;
        async Task ExecuteOneAsync(PlannedAction a)
        {
            try { await ExecuteActionAsync(a).ConfigureAwait(false); }
            catch { await executionCancellation.CancelAsync().ConfigureAwait(false); throw; }
        }
        async Task ExecuteActionAsync(PlannedAction a)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (a.Kind != ActionKind.Verify && !history.IsEmpty)
            {
                CommitArtifactRecord? prior = _catalog.Find(history, a);
                if (prior is not null) { Console.WriteLine($"Git artifact candidate: {prior.Commit} {a.ProjectPath} {a.VariantKey}"); }
            }
            if (a.Kind != ActionKind.Verify && _store.TryRestore(a.InputKey, a.OutputDirectories, out ArtifactManifest? restored))
            {
                Console.WriteLine($"Cache hit: {a.Id} {a.InputKey}");
                if (a.Worker == "MSBuild" && a.Kind == ActionKind.Build && !plan.NoRestore && _worker is IBuildPreparationWorker preparation)
                {
                    await preparation.RestoreAsync(plan, a, cancellationToken);
                }
                await NativeConsumer.PlaceAsync(_root, _dotnet, plan, a, false, cancellationToken);
                await ValidateCurrentInputsAsync();
                _store.WriteReceipt(planId, a, _store.Capture(a.InputKey, a.OutputDirectories));
                if (commitIdentity) { _catalog.Record(plan.HeadCommit, a); }
                return;
            }
            if ((a.Kind is ActionKind.Reuse or ActionKind.Build) && !a.Affected && plan.MissingArtifacts == MissingArtifactPolicy.RequirePrebuilt)
            {
                throw new InvalidOperationException($"RequirePrebuilt: missing or corrupt artifact {a.InputKey} ({a.Id})");
            }

            IBuildActionWorker activeWorker = a.Worker == "MSBuild" ? _worker : _nativeWorker ?? throw new NotSupportedException($"No worker registered for {a.Worker}");
            Console.WriteLine($"Execute {a.Kind}: {a.Id} {a.InputKey}");
            if (a.Worker == "MSBuild" && a.Kind != ActionKind.Verify
                && NativeConsumer.DeploymentActions(plan, a).Any(dependency => NativeConsumer.Results(plan, dependency).Length != 0))
            {
                foreach (string directory in a.OutputDirectories)
                {
                    string path = ArtifactPaths.Resolve(_root, directory);
                    if (Directory.Exists(path)) { _ = ArtifactPaths.Files(_root, directory).ToArray(); Directory.Delete(path, true); }
                }
            }

            await activeWorker.ExecuteAsync(plan, a, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            // A successful compiler exit does not authorize publishing an artifact
            // under stale inputs when files, tools, HEAD, or inventory changed mid-build.
            await ValidateCurrentInputsAsync();
            if (a.Kind != ActionKind.Verify)
            {
                await NativeConsumer.PlaceAsync(_root, _dotnet, plan, a, true, cancellationToken);
                ArtifactManifest manifest = _store.Capture(a.InputKey, a.OutputDirectories); _store.Save(manifest);
                await NativeConsumer.PlaceAsync(_root, _dotnet, plan, a, false, cancellationToken);
                _store.WriteReceipt(planId, a, _store.Capture(a.InputKey, a.OutputDirectories));
                if (commitIdentity) { _catalog.Record(plan.HeadCommit, a); }
            }
        }
        var pending = order.Where(action => selected.Contains(action.Id)).ToList();
        var completed = new HashSet<string>(StringComparer.Ordinal);
        while (pending.Count != 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            PlannedAction[] ready = pending.Where(action => action.PrerequisiteIds.All(id => !selected.Contains(id) || completed.Contains(id))).ToArray();
            if (ready.Length == 0) { throw new InvalidDataException("No executable action in validated graph."); }
            var batch = new List<PlannedAction> { ready[0] };
            if (ready[0].Kind == ActionKind.Build && ready[0].Worker == "MSBuild")
            {
                StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                foreach (PlannedAction candidate in ready.Skip(1).Where(action => action.Kind == ActionKind.Build && action.Worker == "MSBuild"))
                {
                    if (batch.Count >= _maxBuildParallelism) { break; }
                    bool overlaps = batch.Any(active => active.InputKey == candidate.InputKey || active.OutputDirectories.Any(left => candidate.OutputDirectories.Any(right =>
                        left.Equals(right, comparison) || left.StartsWith(right + "/", comparison) || right.StartsWith(left + "/", comparison))));
                    if (!overlaps) { batch.Add(candidate); }
                }
            }
            // Join every worker before releasing the cache lock or invalidating projections on failure.
            await Task.WhenAll(batch.Select(ExecuteOneAsync)).ConfigureAwait(false);
            foreach (PlannedAction action in batch) { completed.Add(action.Id); pending.Remove(action); }
        }

    }
}

/// <summary>Executes a single evaluated project variant without compiling project references.</summary>
/// <param name="root">The repository root used to resolve and validate paths.</param>
/// <param name="dotnetPath">The selected dotnet executable for the pinned SDK.</param>
/// <param name="noRestore">Forbids SDK restore for this invocation, including saved plans.</param>
public sealed class MSBuildWorker(string root, string dotnetPath = "dotnet", bool noRestore = false) : IBuildActionWorker, IBuildPreparationWorker
{
    private readonly PlannedReferences.Context _projections = new();
    internal int ReferenceEvaluationCount => _projections.TotalEvaluationCount;
    internal static string EscapeProperty(string value) => value.Replace("%", "%25", StringComparison.Ordinal).Replace(";", "%3B", StringComparison.Ordinal);
    /// <summary>Escapes a validated MSBuild property name/value as a single process argument.</summary>
    /// <param name="name">The validated property name.</param>
    /// <param name="value">The literal property value, including any semicolons.</param>
    public static string PropertyArgument(string name, string value) => "-p:" + name + "=" +
        (name.Equals("DefaultItemExcludesInProjectFolder", StringComparison.OrdinalIgnoreCase)
            ? "\"" + value.Replace("%", "%25", StringComparison.Ordinal).Replace("\"", "%22", StringComparison.Ordinal) + "\""
            : EscapeProperty(value));
    internal static string Configuration(BuildPlan plan, PlannedAction action) => action.Properties.TryGetValue("Configuration", out string? value) ? value : plan.Configuration;
    internal static string? Runtime(BuildPlan plan, PlannedAction action) => action.Properties.TryGetValue("RuntimeIdentifier", out string? value) ? value : plan.Runtime;
    /// <summary>Performs execute asynchronously, observing cancellation.</summary>
    /// <param name="plan">The validated immutable build plan.</param>
    /// <param name="action">The authorized action to execute or inspect.</param>
    /// <param name="cancellationToken">The cancellation request for this operation.</param>
    public async Task ExecuteAsync(BuildPlan plan, PlannedAction action, CancellationToken cancellationToken)
    {
        if (action.Kind == ActionKind.Verify) { RunSelection.ValidateTestArguments(action.RunnerArguments); }
        (IReadOnlyList<string> Arguments, IReadOnlyDictionary<string, string> Environment) invocation = await PrepareInvocationAsync(plan, action, cancellationToken);
        IReadOnlyList<string> common = invocation.Arguments;
        IReadOnlyDictionary<string, string> environment = invocation.Environment;

        if (action.Kind == ActionKind.Verify)
        {
            if (action.TestConcurrency is int concurrency)
            {
                if (concurrency is < 1 or > 64) { throw new ArgumentOutOfRangeException(nameof(action), "Test concurrency must be 1-64."); }
                bool cpu = string.Equals(action.Category, "Cpu", StringComparison.OrdinalIgnoreCase);
                var testEnvironment = environment.ToDictionary(pair => pair.Key, pair => pair.Value);
                testEnvironment["LUMYTE_CPU_METHOD_PARALLELISM"] = cpu ? concurrency.ToString(System.Globalization.CultureInfo.InvariantCulture) : "";
                testEnvironment["LUMYTE_TEST_SERIAL"] = cpu ? "" : "1";
                if (cpu)
                {
                    foreach (string name in new[] { "LUMYTE_GRAPHICS_GPU_TESTS", "LUMYTE_OPENAL_TESTS", "LUMYTE_UI_BENCHMARK_GPU" }) { testEnvironment[name] = ""; }
                }
                else if (OperatingSystem.IsLinux())
                { testEnvironment["LD_LIBRARY_PATH"] = Path.Combine(root, "artifacts/dev-env/dxc/lib") + ":" + System.Environment.GetEnvironmentVariable("LD_LIBRARY_PATH"); }
                environment = testEnvironment;
            }
            await ProcessRunner.RunAsync(dotnetPath, new[] { "test" }.Concat(common).Concat(["--no-build", "--no-restore"]).Concat(action.RunnerArguments), root, cancellationToken, environment); return;
        }
        if (action.Kind == ActionKind.Publish)
        {
            await ProcessRunner.RunAsync(dotnetPath, new[] { "publish" }.Concat(common).Concat(["-p:PublishDir=" + EscapeProperty(ArtifactPaths.Resolve(root, action.OutputDirectories[0]) + Path.DirectorySeparatorChar), "--no-build", "--no-restore"]), root, cancellationToken, environment); return;
        }
        if (!plan.NoRestore && !noRestore) { await ProcessRunner.RunAsync(dotnetPath, new[] { "restore", "--no-dependencies" }.Concat(common), root, cancellationToken, environment); }
        await ProcessRunner.RunAsync(dotnetPath, new[] { action.Kind == ActionKind.Publish ? "publish" : "build" }.Concat(common).Concat(["--no-restore"]), root, cancellationToken, environment);
    }
    /// <summary>Restores only machine-local SDK assets; never compiles the project.</summary>
    /// <param name="plan">The authorized plan.</param>
    /// <param name="action">The cached managed action.</param>
    /// <param name="cancellationToken">The cancellation request.</param>
    public async Task RestoreAsync(BuildPlan plan, PlannedAction action, CancellationToken cancellationToken)
    {
        if (noRestore || plan.NoRestore) { return; }
        (IReadOnlyList<string> Arguments, IReadOnlyDictionary<string, string> Environment) invocation = await PrepareInvocationAsync(plan, action, cancellationToken);
        await ProcessRunner.RunAsync(dotnetPath, new[] { "restore", "--no-dependencies" }.Concat(invocation.Arguments), root, cancellationToken, invocation.Environment);
    }
    /// <summary>Prepares an invocation with the same reference/native projection and guards as managed workers.</summary>
    /// <param name="plan">The validated owning build plan.</param>
    /// <param name="action">The already prepared managed root action.</param>
    /// <param name="cancellationToken">The cancellation request.</param>
    /// <returns>Escaped common arguments and the plan-guard environment.</returns>
    public async Task<(IReadOnlyList<string> Arguments, IReadOnlyDictionary<string, string> Environment)> PrepareInvocationAsync(
        BuildPlan plan, PlannedAction action, CancellationToken cancellationToken = default)
    {
        string project = ArtifactPaths.Resolve(root, action.ProjectPath);
        var environment = new Dictionary<string, string> { ["LUMYTE_PLAN_EXECUTION"] = "1", ["LUMYTE_PLAN_PROJECT"] = project };
        var common = new List<string> { project, "-p:Configuration=" + EscapeProperty(Configuration(plan, action)), "-p:BuildProjectReferences=false", "-p:LumytePlanExecution=true", "-p:LumytePlannedProject=" + EscapeProperty(project), "-p:LumyteNativeSkip=true", "-p:LumyteBuildCacheAssembly=" + EscapeProperty(typeof(PlanExecutor).Assembly.Location), "-p:LumyteBuildRepositoryRoot=" + EscapeProperty(root) };
        string? props = await _projections.WriteAsync(root, dotnetPath, plan, action, cancellationToken);
        if (props != null)
        {
            common.Add("-p:CustomBeforeMicrosoftCommonTargets=" + EscapeProperty(props));
        }

        foreach (KeyValuePair<string, string> property in action.Properties)
        {
            if (new[] { "BuildProjectReferences", "LumytePlanExecution", "LumytePlannedProject", "LumyteNativeSkip", "CustomBeforeMicrosoftCommonTargets", "PublishDir", "LumyteBuildCacheAssembly", "LumyteBuildRepositoryRoot" }.Contains(property.Key, StringComparer.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("Reserved worker property override");
            }

            if (string.IsNullOrEmpty(property.Key) || property.Key.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_'))
            {
                throw new InvalidDataException("Unsafe property");
            }

            if (property.Key is "Configuration" or "RuntimeIdentifier")
            {
                continue;
            }

            common.Add(PropertyArgument(property.Key, property.Value));
        }
        if (Runtime(plan, action) is { } runtime)
        {
            common.Add("-p:RuntimeIdentifier=" + EscapeProperty(runtime));
        }

        return (common, environment);
    }

}

/// <summary>Runs argument-array processes and reaps the process tree on cancellation.</summary>
public static class ProcessRunner
{
    /// <summary>Performs run asynchronously, observing cancellation.</summary>
    /// <param name="executable">The executable used by this operation.</param>
    /// <param name="arguments">The arguments used by this operation.</param>
    /// <param name="workingDirectory">The working directory used by this operation.</param>
    /// <param name="token">The cancellation request for this operation.</param>
    /// <param name="environment">The environment used by this operation.</param>
    public static async Task<string> RunAsync(string executable, IEnumerable<string> arguments, string workingDirectory, CancellationToken token, IReadOnlyDictionary<string, string>? environment = null)
    {
        token.ThrowIfCancellationRequested();
        var info = new ProcessStartInfo(executable) { WorkingDirectory = workingDirectory, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        if (environment != null)
        {
            foreach (KeyValuePair<string, string> pair in environment)
            {
                info.Environment[pair.Key] = pair.Value;
            }
        }

        // A detached MSBuild node can inherit these redirected pipes and prevent EOF
        // long after the requested command exits. Workers must not outlive the command.
        info.Environment["MSBUILDDISABLENODEREUSE"] = "1";
        info.Environment["DOTNET_CLI_USE_MSBUILD_SERVER"] = "0";

        using Process process = Process.Start(info) ?? throw new IOException("Worker failed to start");
        Task<string> stdout = process.StandardOutput.ReadToEndAsync(); Task<string> stderr = process.StandardError.ReadToEndAsync();
        try { await process.WaitForExitAsync(token); }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }

            await process.WaitForExitAsync(CancellationToken.None); await Task.WhenAll(stdout, stderr); throw;
        }
        string output = await stdout; string errors = await stderr;
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"{executable} failed ({process.ExitCode}):\n{output}\n{errors}");
        }

        return output;
    }
}
