using System.Collections.Concurrent;

namespace Lumyte.Resources.Tests;

/// <summary>Verifies logical ownership between initial publication and acquisition completion.</summary>
public sealed partial class ResourceAcquisitionLifetimeTests
{
    private static readonly ResourceKey<Value> _key = new("asset");

    private sealed class BlockingProvider : IResourceRuntimeDependency, IDisposable
    {
        private readonly ManualResetEventSlim _resume = new();
        private int _blockNextSnapshot;

        public event EventHandler? Changed
        {
            add
            {
            }

            remove
            {
            }
        }

        public string Id => "publication-barrier";

        public object Identity => this;

        public ResourceRuntimeSnapshot Snapshot
        {
            get
            {
                if (Interlocked.Exchange(ref _blockNextSnapshot, 0) != 0)
                {
                    Blocked.TrySetResult();
                    if (!_resume.Wait(TimeSpan.FromSeconds(10)))
                    {
                        throw new TimeoutException("The pending acquisition was not resumed.");
                    }
                }

                return new(1, true, 0);
            }
        }

        internal TaskCompletionSource Blocked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Dispose() => _resume.Dispose();

        internal void BlockNextSnapshot() => Volatile.Write(ref _blockNextSnapshot, 1);

        internal void Resume() => _resume.Set();
    }

    private sealed class Runtime(BlockingProvider? provider = null) : IResourceRuntime
    {
        public IResourceExecutor Executor { get; } = new Executor();

        public IReadOnlyList<IResourceRuntimeDependency> Dependencies => provider is null ? [] : [provider];
    }

    private sealed class Executor : IResourceExecutor
    {
        public ValueTask BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
            => new(Task.Run(async () => await context.ExecuteAsync(cancellationToken), CancellationToken.None));

        public ValueTask ReleaseAsync(IResourceStage stage, IResourceRuntime runtime, object resource)
            => stage.ReleaseAsync(resource, runtime);
    }

    private sealed class Source : IResourceSource
    {
        internal string Revision { get; set; } = "one";

        public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default)
            => ValueTask.FromResult<ResourceSourceSnapshot>(new Snapshot(id, Revision));

        public ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default)
            => ValueTask.FromResult<string?>(Revision);
    }

    private sealed class Snapshot(ResourceId id, string revision) : ResourceSourceSnapshot
    {
        public override ResourceId Id => id;

        public override string Revision => revision;

        public override long? Length => 0;

        public override bool CanReadRange => true;

        public override ValueTask<Stream> OpenReadAsync(long offset = 0, long? length = null, CancellationToken cancellationToken = default)
            => ValueTask.FromResult<Stream>(new MemoryStream());

        public override ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class Value(string revision)
    {
        internal string Revision { get; } = revision;

        internal bool Released { get; set; }
    }

    private sealed class Stage(BlockingProvider? provider = null, bool failFirst = false) : IResourceSourceStage<Value>
    {
        private int _builds;

        internal TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal TaskCompletionSource Continue { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal ConcurrentQueue<Value> Outputs { get; } = new();

        internal int Builds => Volatile.Read(ref _builds);

        public async ValueTask<Value> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            int build = Interlocked.Increment(ref _builds);
            if (build == 1)
            {
                Entered.TrySetResult();
                await Continue.Task.WaitAsync(cancellationToken);
                if (failFirst)
                {
                    throw new IOException("The first shared build failed.");
                }
            }

            ResourceSourceSnapshot input = await context.OpenSourceAsync(context.Address.Id, cancellationToken: cancellationToken);
            if (build == 1)
            {
                // This stage does not consume the provider. Its next observation is the acquire continuation.
                provider?.BlockNextSnapshot();
            }

            Value output = new(input.Revision);
            Outputs.Enqueue(output);
            return output;
        }

        public ValueTask ReleaseAsync(Value resource)
        {
            resource.Released = true;
            return ValueTask.CompletedTask;
        }
    }
}
