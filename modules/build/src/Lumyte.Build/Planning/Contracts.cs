using System.Collections.Immutable;

namespace Lumyte.Build.Planning;

/// <summary>Controls whether missing unchanged dependencies may be compiled.</summary>
public enum MissingArtifactPolicy
{ /// <summary>Allows required missing dependencies to be compiled.</summary>
    BuildMissing, /// <summary>Rejects compilation of unchanged dependencies when matching artifacts are unavailable.</summary>
    RequirePrebuilt
}
/// <summary>Identifies a build-plan execution phase.</summary>
public enum ActionKind
{ /// <summary>Restores an existing matching artifact without compilation.</summary>
    Reuse, /// <summary>Prepares a build result, reusing a matching artifact when available.</summary>
    Build, /// <summary>Prepares selected distribution outputs without implicit managed compilation.</summary>
    Publish, /// <summary>Runs a selected verification without reusing an earlier test result.</summary>
    Verify
}

/// <summary>Selects Git revisions, working-tree inclusion, configuration, and cache policy.</summary>
/// <param name="BaseRef">The base ref used by this operation.</param>
/// <param name="HeadRef">The head ref used by this operation.</param>
/// <param name="IncludeWorkingTree">The include working tree used by this operation.</param>
/// <param name="MissingArtifacts">The missing artifacts used by this operation.</param>
public sealed record PlanningRequest(string BaseRef, string HeadRef, bool IncludeWorkingTree, MissingArtifactPolicy MissingArtifacts)
{
    /// <summary>Gets or initializes whether every managed project variant uses stable, repository-local isolated bin and obj directories. Disabled by default.</summary>
    public bool IsolateVariantOutputs { get; init; }
    /// <summary>Selects every requested root rather than only changed roots.</summary>
    public bool BuildAll { get; init; }
    /// <summary>Verifies all requested test roots, including unchanged ones, instead of affected tests only.</summary>
    public bool VerifyAllRequestedTests { get; init; }
    /// <summary>Repository-relative project roots; empty means all owned projects.</summary>
    public ImmutableArray<string> Roots { get; init; } = [];
    /// <summary>Optional test category selection, applied before dependency closure and adapter validation.</summary>
    public string? RequestedCategory { get; init; }
    /// <summary>Global evaluation properties inherited by project references.</summary>
    public ImmutableDictionary<string, string> Properties { get; init; } = ImmutableDictionary<string, string>.Empty;
    /// <summary>Optional distribution profile identity; distinct profiles cannot share publication artifacts.</summary>
    public string? PublishProfile { get; init; }
    /// <summary>Distribution properties included in publication identity.</summary>
    public ImmutableDictionary<string, string> PublishProperties { get; init; } = ImmutableDictionary<string, string>.Empty;
    /// <summary>Gets or initializes the configuration.</summary>
    public string Configuration { get; init; } = "Release";
    /// <summary>Gets or initializes the runtime.</summary>
    public string? Runtime { get; init; }
    /// <summary>Skips NuGet restoration during worker execution; does not change artifact identity.</summary>
    public bool NoRestore { get; init; }
}

/// <summary>Captures a repository-relative input path and its content hash or absence.</summary>
/// <param name="Path">The path used by this operation.</param>
/// <param name="ContentHash">The content hash used by this operation.</param>
public sealed record InputFile(string Path, string? ContentHash);

/// <summary>Contains immutable source identity and the authorized action dependency graph.</summary>
/// <param name="SchemaVersion">The schema version used by this operation.</param>
/// <param name="BaseCommit">The base commit used by this operation.</param>
/// <param name="HeadCommit">The head commit used by this operation.</param>
/// <param name="InputFingerprint">The input fingerprint used by this operation.</param>
/// <param name="Actions">The actions used by this operation.</param>
public sealed record BuildPlan(int SchemaVersion, string BaseCommit, string HeadCommit, string InputFingerprint, ImmutableArray<PlannedAction> Actions)
{
    /// <summary>Gets whether only native preparation was planned and managed work requires a new plan.</summary>
    public bool RequiresReplanning { get; init; }
    /// <summary>Requested project roots selected before prerequisite expansion, including preparation-only plans.</summary>
    public ImmutableArray<string> SelectedRootProjects { get; init; } = [];
    /// <summary>Gets the exact managed build actions selected as roots before dependency expansion.</summary>
    public ImmutableArray<string> SelectedRootActionIds { get; init; } = [];
    /// <summary>Gets whether execution requires validation by a repository source; defaults to false for synthetic plans.</summary>
    public bool RequiresSourceValidation { get; init; }
    /// <summary>Gets or initializes the repository root.</summary>
    public string RepositoryRoot { get; init; } = "";
    /// <summary>Gets or initializes the configuration.</summary>
    public string Configuration { get; init; } = "Release";
    /// <summary>Gets or initializes the runtime.</summary>
    public string? Runtime { get; init; }
    /// <summary>Skips NuGet restoration during worker execution; does not change artifact identity.</summary>
    public bool NoRestore { get; init; }
    /// <summary>Gets or initializes the missing artifacts.</summary>
    public MissingArtifactPolicy MissingArtifacts { get; init; }
    /// <summary>Gets or initializes the inputs.</summary>
    public ImmutableArray<InputFile> Inputs { get; init; } = [];
    /// <summary>Gets or initializes the toolchain fingerprint.</summary>
    public string ToolchainFingerprint { get; init; } = "";
    /// <summary>Gets content identities for active SDK binaries and evaluated external tool inputs, using absolute paths.</summary>
    public ImmutableArray<InputFile> ToolchainInputs { get; init; } = [];
}

/// <summary>Describes one authorized variant, prerequisite set, output scope, and selection reasons.</summary>
/// <param name="Id">The id used by this operation.</param>
/// <param name="Kind">The kind used by this operation.</param>
/// <param name="ProjectPath">The project path used by this operation.</param>
/// <param name="VariantKey">The variant key used by this operation.</param>
/// <param name="InputKey">The input key used by this operation.</param>
/// <param name="PrerequisiteIds">The prerequisite ids used by this operation.</param>
/// <param name="Reasons">The reasons used by this operation.</param>
public sealed record PlannedAction(string Id, ActionKind Kind, string ProjectPath, string VariantKey, string InputKey, ImmutableArray<string> PrerequisiteIds, ImmutableArray<string> Reasons)
{
    /// <summary>Gets or initializes the worker.</summary>
    public string Worker { get; init; } = "MSBuild";
    /// <summary>Direct managed prerequisites whose runtime/publication assets flow to this consumer.</summary>
    public ImmutableArray<string> DeploymentPrerequisiteIds { get; init; } = [];
    /// <summary>Whether deployment edges were captured by evaluation rather than omitted by a legacy synthetic plan.</summary>
    public bool HasEvaluatedDeploymentEdges { get; init; }
    /// <summary>Gets or initializes the affected.</summary>
    public bool Affected { get; init; } = true;
    /// <summary>Gets or initializes the output directories.</summary>
    public ImmutableArray<string> OutputDirectories { get; init; } = [];
    /// <summary>Gets or initializes the properties.</summary>
    public ImmutableDictionary<string, string> Properties { get; init; } = ImmutableDictionary<string, string>.Empty;
    /// <summary>Gets or initializes the category.</summary>
    public string? Category { get; init; }
    /// <summary>Gets or initializes the payload.</summary>
    public string? Payload { get; init; }
    /// <summary>Literal runner-only arguments for verification; never used by build or restore.</summary>
    public ImmutableArray<string> RunnerArguments { get; init; } = [];
    /// <summary>Optional test method concurrency; activates category-specific test environment isolation.</summary>
    public int? TestConcurrency { get; init; }
}

/// <summary>Creates deterministic plans from Git changes and evaluated project dependencies.</summary>
public interface IBuildPlanner
{
    /// <summary>Performs create asynchronously, observing cancellation.</summary>
    /// <param name="request">The request used by this operation.</param>
    /// <param name="cancellationToken">The cancellation request for this operation.</param>
    Task<BuildPlan> CreateAsync(PlanningRequest request, CancellationToken cancellationToken);
}

/// <summary>Executes selected plan actions while checking inputs and prerequisite completion.</summary>
public interface IPlanExecutor
{
    /// <summary>Performs execute asynchronously, observing cancellation.</summary>
    /// <param name="plan">The validated immutable build plan.</param>
    /// <param name="requestedActionIds">The exact action identifiers allowed to execute.</param>
    /// <param name="cancellationToken">The cancellation request for this operation.</param>
    Task ExecuteAsync(BuildPlan plan, ImmutableArray<string> requestedActionIds, CancellationToken cancellationToken);
}
