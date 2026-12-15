using Xunit;

namespace Lumyte.Execution.Tests;

/// <summary>Checks module identities, enumeration, dependency ordering, and atomic endpoint preparation.</summary>
public sealed partial class ModuleCollectionTests
{
    /// <summary>Stopping cannot strand cleanup after an uncancelable external startup operation finishes.</summary>
    /// <returns>The test completion.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task QuiescingStartupContextCanFinishCleanupAsync()
    {
        // Keep the fixed Host off the pool while awaiting pool-scheduled startup/stop continuations.
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var host = new Thread(() =>
        {
            try
            {
                RunQuiescingStartupContext();
                completion.SetResult();
            }
            catch (Exception error)
            {
                completion.SetException(error);
            }
        })
        { IsBackground = true };
        host.Start();
        await completion.Task;
    }
}
