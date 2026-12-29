using System.Collections.Immutable;

namespace Lumyte.Build.Planning;

/// <summary>Supplies prepared repository data without coupling the engine to a version-control implementation.</summary>
public interface IRepositorySource
{
    /// <summary>Prepares immutable evaluation directories, changed paths, and the source inventory.</summary>
    /// <param name="request">The requested source revisions and working-tree policy.</param>
    /// <param name="cancellationToken">Cancellation for preparation.</param>
    Task<RepositorySnapshot> PrepareAsync(PlanningRequest request, CancellationToken cancellationToken);

    /// <summary>Reads current source identity and inventory for pre-execution validation.</summary>
    /// <param name="cancellationToken">Cancellation for the source read.</param>
    Task<RepositoryState> ReadStateAsync(CancellationToken cancellationToken);
}

/// <summary>Supplies deterministic reachable history without requiring Git inside the engine.</summary>
public interface IRepositoryHistory
{
    /// <summary>Returns the requested head followed by its ancestors in topological order.</summary>
    Task<ImmutableArray<string>> ReadHistoryAsync(string headCommit, CancellationToken cancellationToken);
}

/// <summary>Captures the current repository identity and repository-relative input paths.</summary>
/// <param name="HeadCommit">The current source revision identifier.</param>
/// <param name="Inventory">The current repository-relative input inventory.</param>
public sealed record RepositoryState(string HeadCommit, ImmutableArray<string> Inventory);

/// <summary>Owns prepared source directories and their cleanup lifetime.</summary>
/// <remarks>Creates a source snapshot lease with immutable source data.</remarks>
/// <param name="baseCommit">The resolved baseline revision.</param>
/// <param name="headCommit">The resolved tested revision.</param>
/// <param name="baseDirectory">The baseline evaluation directory.</param>
/// <param name="headDirectory">The tested evaluation directory.</param>
/// <param name="changedPaths">Repository-relative changed, renamed, or removed paths.</param>
/// <param name="inventory">Repository-relative tested input paths.</param>
/// <param name="cleanup">Optional asynchronous cleanup for owned directories.</param>
public sealed class RepositorySnapshot(string baseCommit, string headCommit, string baseDirectory, string headDirectory,
    ImmutableArray<string> changedPaths, ImmutableArray<string> inventory, Func<ValueTask>? cleanup = null) : IAsyncDisposable
{
    private Func<ValueTask>? _cleanup = cleanup;

    /// <summary>Gets the resolved baseline revision.</summary>
    public string BaseCommit { get; } = baseCommit;
    /// <summary>Gets the resolved tested revision.</summary>
    public string HeadCommit { get; } = headCommit;
    /// <summary>Gets the baseline evaluation directory.</summary>
    public string BaseDirectory { get; } = baseDirectory;
    /// <summary>Gets the tested evaluation directory.</summary>
    public string HeadDirectory { get; } = headDirectory;
    /// <summary>Gets repository-relative changed paths.</summary>
    public ImmutableArray<string> ChangedPaths { get; } = changedPaths;
    /// <summary>Gets the tested input inventory.</summary>
    public ImmutableArray<string> Inventory { get; } = inventory;
    /// <summary>Releases owned source directories exactly once.</summary>
    public ValueTask DisposeAsync() => Interlocked.Exchange(ref _cleanup, null)?.Invoke() ?? ValueTask.CompletedTask;
}
