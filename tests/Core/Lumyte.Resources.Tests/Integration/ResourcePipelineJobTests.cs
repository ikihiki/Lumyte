using Xunit;

namespace Lumyte.Resources.Tests;

/// <summary>Verifies pipeline job reuse, runtime boundaries and shared dependency lifetimes.</summary>
public sealed partial class ResourcePipelineJobTests
{
    /// <summary>Requests explicitly made outside a workflow are dispatched instead of executing on an arbitrary thread.</summary>
    [Trait("Execution", "Integration")]
    [Fact]
    public void OffWorkflowRequestDoesNotInlineDependency()
    {
        using Host host = new(2);
        SynchronizationContext? rootJob = null;
        SynchronizationContext? childJob = null;
        var stage = new Stage(async (context, token) =>
        {
            if (context.Address.Subresource == "child")
            {
                childJob = SynchronizationContext.Current;
                Assert.NotNull(childJob);
                return new Value(1);
            }

            rootJob = SynchronizationContext.Current;
            Value child = await Task.Run(async () => await context.RequireAsync(Key("child"), cancellationToken: token), token);
            return new Value(child.Number + 1);
        });
        ResourceManager manager = host.Create([stage]);
        using ResourceReference<Value> reference = host.Complete(manager.RetainAsync(Key("root")).AsTask());
        Assert.NotSame(rootJob, childJob);
        Assert.Equal(2, host.Default.Builds);
    }

    /// <summary>A cancellation continuation accepted before dependency completion is drained even when its caller returned.</summary>
    /// <param name="failChild">Whether the dependency fails after the cancellation notification.</param>
    [Trait("Execution", "Integration")]
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IgnoredCanceledDependencyCompletesBeforeItsWorkflowCloses(bool failChild)
    {
        using Host host = new(1);
        using CancellationTokenSource canceled = new();
        var ready = new TaskCompletionSource();
        bool entered = false;
        Task<Value>? ignored = null;
        var stage = new Stage(async (context, _) =>
        {
            if (context.Address.Subresource == "child")
            {
                entered = true;
                await ready.Task;
                Exception? notificationFailure = null;
                var notifier = new Thread(() =>
                {
                    try
                    {
                        canceled.Cancel();
                    }
                    catch (Exception error)
                    {
                        notificationFailure = error;
                    }
                });
                notifier.Start();

                // Post the cancellation continuation from another thread while this workflow dispatch is active.
                Assert.True(notifier.Join(TimeSpan.FromSeconds(10)), "Cancellation notification did not finish.");
                Assert.Null(notificationFailure);
                if (failChild)
                {
                    throw new IOException("Child failed after the cancellation callback was queued.");
                }

                return new Value(1);
            }

            ignored = context.RequireAsync(Key("child"), cancellationToken: canceled.Token).AsTask();
            return new Value(2);
        });
        ResourceManager manager = host.Create([stage]);
        Task<ResourceReference<Value>> loading = manager.RetainAsync(Key("root")).AsTask();
        host.Until(() => entered);
        ready.SetResult();
        host.Until(() => loading.IsCompleted);
        if (failChild)
        {
            Assert.Throws<IOException>(() => loading.GetAwaiter().GetResult());
        }
        else
        {
            using ResourceReference<Value> reference = host.Complete(loading);
            using ResourceLease<Value> lease = reference.Pin();
            Assert.Equal(2, lease.Value.Number);
        }

        Assert.NotNull(ignored);
        Assert.True(ignored.IsCompleted, "An accepted cancellation continuation must complete before its workflow closes.");
        Assert.ThrowsAny<OperationCanceledException>(() => ignored.GetAwaiter().GetResult());
    }
}
