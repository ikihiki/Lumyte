namespace Lumyte.Resources;

/// <summary>Dispatches bounded dependent CPU preparation through registered resource runtimes.</summary>
public sealed partial class ResourceManager
{
    /// <summary>Runs caller-owned CPU preparation on the executor registered for a resource type.</summary>
    /// <typeparam name="TResource">The registered type selecting the CPU execution environment.</typeparam>
    /// <param name="work">Caller-owned work; retain its input leases through actual completion.</param>
    /// <param name="cancellationToken">Cooperative cancellation of the scheduled work.</param>
    /// <returns>Actual completion; no detached work or resource publication is performed.</returns>
    public async ValueTask ExecuteCpuWorkAsync<TResource>(IResourceStreamWork work, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(work);
        cancellationToken.ThrowIfCancellationRequested();
        IResourceExecutor executor;
        lock (_gate)
        {
            EnsureRunning();
            if (!_stages.TryGetValue(typeof(TResource).TypeHandle, out (IResourceStage Stage, IResourceRuntime Runtime) registration))
            {
                throw new ArgumentException("The CPU work resource type is not registered.", nameof(TResource));
            }

            executor = _executors[registration.Runtime];
            _operations++;
        }

        try
        {
            await executor.StreamAsync(work, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
            {
                _operations--;
            }
        }
    }
}
