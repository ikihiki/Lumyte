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

/// <summary>Validates immutable inputs and executes only the requested action identifiers.</summary>
public sealed class PlanExecutor : IPlanExecutor
{
    readonly string _root;
    readonly ArtifactStore _store;
    readonly IBuildActionWorker _worker;
    readonly IBuildActionWorker? _nativeWorker;
    readonly string _dotnet;
    readonly IRepositorySource? _source;
    /// <summary>Performs plan executor for the build operation.</summary>
    /// <param name="root">The repository root used to resolve and validate paths.</param>
    /// <param name="cacheRoot">The cache root used by this operation.</param>
    /// <param name="dotnetPath">The selected dotnet executable for the pinned SDK.</param>
    /// <param name="worker">The worker used by this operation.</param>
    /// <param name="nativeWorker">The native worker used by this operation.</param>
    /// <param name="source">The repository source used for pre-execution validation.</param>
    public PlanExecutor(string root, string? cacheRoot = null, string dotnetPath = "dotnet", IBuildActionWorker? worker = null, IBuildActionWorker? nativeWorker = null, IRepositorySource? source = null)
    {
        _root = Path.GetFullPath(root); _store = new(_root, cacheRoot); _dotnet = dotnetPath;
        _worker = worker ?? new MSBuildWorker(_root, dotnetPath); _nativeWorker = nativeWorker; _source = source;
    }
    /// <summary>Performs execute asynchronously, observing cancellation.</summary>
    /// <param name="plan">The validated immutable build plan.</param>
    /// <param name="requestedActionIds">The exact action identifiers allowed to execute.</param>
    /// <param name="cancellationToken">The cancellation request for this operation.</param>
    public async Task ExecuteAsync(BuildPlan plan, ImmutableArray<string> requestedActionIds, CancellationToken cancellationToken)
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
                    throw new InvalidDataException("Output directory contains plan inputs");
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
        string planId = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(plan))));
        using IDisposable exclusion = await _store.AcquireAsync(cancellationToken);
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

        foreach (PlannedAction? a in order.Where(a => selected.Contains(a.Id)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (a.Kind != ActionKind.Verify && _store.TryRestore(a.InputKey, a.OutputDirectories, out ArtifactManifest? restored))
            {
                Console.WriteLine($"Cache hit: {a.Id} {a.InputKey}");
                await NativeConsumer.PlaceAsync(_root, _dotnet, plan, a, false, cancellationToken);
                _store.WriteReceipt(planId, a, _store.Capture(a.InputKey, a.OutputDirectories)); continue;
            }
            if ((a.Kind is ActionKind.Reuse or ActionKind.Build) && !a.Affected && plan.MissingArtifacts == MissingArtifactPolicy.RequirePrebuilt)
            {
                throw new InvalidOperationException($"RequirePrebuilt: missing or corrupt artifact {a.InputKey} ({a.Id})");
            }

            IBuildActionWorker activeWorker = a.Worker == "MSBuild" ? _worker : _nativeWorker ?? throw new NotSupportedException($"No worker registered for {a.Worker}");
            Console.WriteLine($"Execute {a.Kind}: {a.Id} {a.InputKey}");
            if (a.Worker == "MSBuild" && a.Kind != ActionKind.Verify && NativeConsumer.Results(plan, a).Length != 0)
            {
                foreach (string directory in a.OutputDirectories)
                {
                    string path = ArtifactPaths.Resolve(_root, directory);
                    if (Directory.Exists(path)) { _ = ArtifactPaths.Files(_root, directory).ToArray(); Directory.Delete(path, true); }
                }
            }

            await activeWorker.ExecuteAsync(plan, a, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (a.Kind != ActionKind.Verify)
            {
                await NativeConsumer.PlaceAsync(_root, _dotnet, plan, a, true, cancellationToken);
                ArtifactManifest manifest = _store.Capture(a.InputKey, a.OutputDirectories); _store.Save(manifest);
                await NativeConsumer.PlaceAsync(_root, _dotnet, plan, a, false, cancellationToken);
                _store.WriteReceipt(planId, a, _store.Capture(a.InputKey, a.OutputDirectories));
            }
        }
    }
}

/// <summary>Executes a single evaluated project variant without compiling project references.</summary>
/// <param name="root">The repository root used to resolve and validate paths.</param>
/// <param name="dotnetPath">The selected dotnet executable for the pinned SDK.</param>
public sealed class MSBuildWorker(string root, string dotnetPath = "dotnet") : IBuildActionWorker
{
    internal static string EscapeProperty(string value) => value.Replace("%", "%25", StringComparison.Ordinal).Replace(";", "%3B", StringComparison.Ordinal);
    internal static string Configuration(BuildPlan plan, PlannedAction action) => action.Properties.TryGetValue("Configuration", out string? value) ? value : plan.Configuration;
    internal static string? Runtime(BuildPlan plan, PlannedAction action) => action.Properties.TryGetValue("RuntimeIdentifier", out string? value) ? value : plan.Runtime;
    /// <summary>Performs execute asynchronously, observing cancellation.</summary>
    /// <param name="plan">The validated immutable build plan.</param>
    /// <param name="action">The authorized action to execute or inspect.</param>
    /// <param name="cancellationToken">The cancellation request for this operation.</param>
    public async Task ExecuteAsync(BuildPlan plan, PlannedAction action, CancellationToken cancellationToken)
    {
        string project = ArtifactPaths.Resolve(root, action.ProjectPath);
        var environment = new Dictionary<string, string> { ["LUMYTE_PLAN_EXECUTION"] = "1", ["LUMYTE_PLAN_PROJECT"] = project };
        var common = new List<string> { project, "-p:Configuration=" + EscapeProperty(Configuration(plan, action)), "-p:BuildProjectReferences=false", "-p:LumytePlanExecution=true", "-p:LumytePlannedProject=" + EscapeProperty(project), "-p:LumyteNativeSkip=true" };
        string? props = NativeConsumer.WriteProps(root, plan, action);
        props = await PlannedReferences.WriteAsync(root, dotnetPath, plan, action, props, cancellationToken);
        if (props != null)
        {
            common.Add("-p:CustomBeforeMicrosoftCommonTargets=" + EscapeProperty(props));
        }

        foreach (KeyValuePair<string, string> property in action.Properties)
        {
            if (new[] { "BuildProjectReferences", "LumytePlanExecution", "LumytePlannedProject", "LumyteNativeSkip", "CustomBeforeMicrosoftCommonTargets", "PublishDir" }.Contains(property.Key, StringComparer.OrdinalIgnoreCase))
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

            common.Add("-p:" + property.Key + "=" + EscapeProperty(property.Value));
        }
        if (Runtime(plan, action) is { } runtime)
        {
            common.Add("-p:RuntimeIdentifier=" + EscapeProperty(runtime));
        }

        if (action.Kind == ActionKind.Verify)
        {
            await ProcessRunner.RunAsync(dotnetPath, new[] { "test" }.Concat(common).Concat(["--no-build", "--no-restore"]), root, cancellationToken, environment); return;
        }
        if (action.Kind == ActionKind.Publish)
        {
            common.Add("-p:PublishDir=" + EscapeProperty(ArtifactPaths.Resolve(root, action.OutputDirectories[0]) + Path.DirectorySeparatorChar));
            await ProcessRunner.RunAsync(dotnetPath, new[] { "publish" }.Concat(common).Concat(["--no-build", "--no-restore"]), root, cancellationToken, environment); return;
        }
        await ProcessRunner.RunAsync(dotnetPath, new[] { "restore" }.Concat(common), root, cancellationToken, environment);
        await ProcessRunner.RunAsync(dotnetPath, new[] { action.Kind == ActionKind.Publish ? "publish" : "build" }.Concat(common).Concat(["--no-restore"]), root, cancellationToken, environment);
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
