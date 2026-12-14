using Lumyte.Memory;
using Xunit;

namespace Lumyte.Resources.Tests;

/// <summary>Checks internal completion delivery independently of ThreadPool timing.</summary>
public sealed partial class ResourceCompletionTests
{
    /// <summary>Dependency success and failure continue on their existing pipeline without a ThreadPool relay.</summary>
    /// <param name="fail">Whether the child fails before returning a value.</param>
    /// <returns>Completion of manager cleanup.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DependencyCompletionStaysOnPipelineAsync(bool fail)
    {
        MemoryManager memory = new();
        var ready = new TaskCompletionSource();
        var context = new HostContext();
        object? managerGate = null;
        bool resumed = false;
        var stage = new Stage(async build =>
        {
            if (build.Address.Subresource == "child")
            {
                await ready.Task;
                if (fail)
                {
                    throw new IOException("child failed");
                }

                return new Value();
            }

            try
            {
                _ = await build.RequireAsync(new ResourceKey<Value>("asset", "child"));
                Assert.False(fail);
            }
            catch (IOException) when (fail)
            {
            }

            Assert.False(Monitor.IsEntered(managerGate!));
            resumed = true;
            return new Value();
        });
        var manager = new ResourceManager("completion", new Source(), [stage], memory, new InlineRuntime());
        managerGate = Gate(manager);
        Task<ResourceReference<Value>>? loading = null;
        context.Run(() => loading = manager.RetainAsync(new ResourceKey<Value>("asset", "root")).AsTask());
        Assert.False(loading!.IsCompleted);
        CompleteWithoutContext(() => ready.SetResult());
        context.Until(() => loading.IsCompleted);
        Assert.True(resumed);
        Assert.Equal(0, context.ForeignPosts);
        if (fail)
        {
            // Handling RequireAsync does not suppress the tracked dependency failure.
            await Assert.ThrowsAnyAsync<Exception>(async () => await loading);
        }
        else
        {
            (await loading).Dispose();
        }

        await manager.DisposeAsync();
        await memory.DisposeAsync();
    }

    /// <summary>Source bookkeeping returns directly to the awaiting pipeline, outside the manager gate.</summary>
    /// <returns>Completion of manager cleanup.</returns>
    [Fact]
    public async Task SourceCompletionPostsDirectlyToPipelineAsync()
    {
        MemoryManager memory = new();
        var source = new Source();
        var context = new HostContext();
        object? managerGate = null;
        var stage = new Stage(async build =>
        {
            _ = await build.OpenSourceAsync(new ResourceId("asset"));
            Assert.False(Monitor.IsEntered(managerGate!));
            return new Value();
        });
        var manager = new ResourceManager("completion", source, [stage], memory, new InlineRuntime());
        managerGate = Gate(manager);
        Task<ResourceReference<Value>>? loading = null;
        context.Run(() => loading = manager.RetainAsync(new ResourceKey<Value>("asset")).AsTask());
        Assert.False(loading!.IsCompleted);
        CompleteWithoutContext(() => source.Ready.SetResult(new Snapshot()));
        context.Until(() => loading.IsCompleted);
        Assert.Equal(0, context.ForeignPosts);
        (await loading).Dispose();
        await manager.DisposeAsync();
        await memory.DisposeAsync();
    }
}
