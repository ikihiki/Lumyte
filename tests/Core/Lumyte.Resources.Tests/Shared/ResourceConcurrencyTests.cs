using System.Collections.Concurrent;
using System.Globalization;
using Lumyte.Memory.DependencyInjection;
using Lumyte.Resources.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Lumyte.Resources.Tests;

/// <summary>Exercises publication races and retained graph provenance through dependency injection.</summary>
public sealed partial class ResourceConcurrencyTests
{
    private static ResourceKey<TestValue> Key(string selector) => new("asset", selector);

    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly ServiceProvider _provider;
        private readonly ResourceExecutionHost _execution;
        private readonly AsyncServiceScope _scope;

        internal Fixture()
            : this(null)
        {
        }

        internal Fixture(Action<RuntimeState>? beforeManager, bool registerRuntime = true)
        {
            ServiceCollection services = new();
            services.AddSingleton(Plan);
            services.AddSingleton(Runtime);
            services.AddMemoryManagement();
            services.AddResources(builder =>
            {
                builder.UseSource<TestSource>();
                if (registerRuntime)
                {
                    builder.UseRuntimeDependency<TestRuntime>("runtime");
                }

                builder.AddSourcePipeline<TestValue, TestStage>();
            });
            _provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
            _execution = new ResourceExecutionHost(_provider);
            _scope = _provider.CreateAsyncScope();
            beforeManager?.Invoke(Runtime);
            Manager = _scope.ServiceProvider.GetRequiredService<ResourceManager>();
        }

        internal BuildPlan Plan { get; } = new();

        internal RuntimeState Runtime { get; } = new();

        internal ResourceManager Manager { get; }

        public async ValueTask DisposeAsync()
        {
            using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(10));
            while (true)
            {
                try
                {
                    await Manager.DisposeAsync();
                    break;
                }
                catch (InvalidOperationException) when (!timeout.IsCancellationRequested)
                {
                    // Cancelled shared loads can finish their manager-owned cleanup after their waiters leave.
                    await Task.Delay(1, timeout.Token);
                }
            }

            await _scope.DisposeAsync();
            await _execution.DisposeAsync();
            await _provider.DisposeAsync();
        }
    }

    private sealed class BuildPlan
    {
        internal ConcurrentDictionary<string, Func<ResourceBuildContext, CancellationToken, ValueTask<TestValue>>> Builds { get; } = new();

        internal Func<TestValue, ValueTask>? Release { get; set; }

        internal int SourceRevision { get; set; } = 1;
    }

    private sealed class TestValue(string label)
    {
        internal string Label { get; } = label;

        internal bool Released { get; set; }
    }

    private sealed class TestStage(BuildPlan plan) : IResourceSourceStage<TestValue>
    {
        public ValueTask<TestValue> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
            => plan.Builds[context.Address.Subresource](context, cancellationToken);

        public async ValueTask ReleaseAsync(TestValue resource)
        {
            Assert.False(resource.Released);
            if (plan.Release is { } release)
            {
                await release(resource);
            }

            resource.Released = true;
        }
    }

    private sealed class TestSource(BuildPlan plan) : IResourceSource
    {
        public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default)
            => ValueTask.FromResult<ResourceSourceSnapshot>(new Snapshot(id, plan.SourceRevision.ToString(CultureInfo.InvariantCulture)));

        public ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default)
            => ValueTask.FromResult<string?>(plan.SourceRevision.ToString(CultureInfo.InvariantCulture));
    }

    private sealed class Snapshot(ResourceId id, string revision) : ResourceSourceSnapshot
    {
        public override ResourceId Id { get; } = id;

        public override string Revision { get; } = revision;

        public override long? Length => 0;

        public override bool CanReadRange => true;

        public override ValueTask<Stream> OpenReadAsync(long offset = 0, long? length = null, CancellationToken cancellationToken = default)
            => ValueTask.FromResult<Stream>(new MemoryStream());

        public override ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class RuntimeState
    {
        internal event EventHandler? Changed;

        internal ResourceRuntimeSnapshot Snapshot { get; private set; } = new(1, true, 0);

        internal void Set(ResourceRuntimeSnapshot snapshot)
        {
            Snapshot = snapshot;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private sealed class TestRuntime(RuntimeState state) : IResourceRuntimeDependency
    {
        public event EventHandler? Changed
        {
            add => state.Changed += value;
            remove => state.Changed -= value;
        }

        public string Id => "runtime";

        public ResourceRuntimeSnapshot Snapshot => state.Snapshot;
    }
}
