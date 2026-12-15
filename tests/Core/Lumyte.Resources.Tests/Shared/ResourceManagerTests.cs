using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text;
using Lumyte.Memory;
using Lumyte.Memory.DependencyInjection;
using Lumyte.Resources.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Lumyte.Resources.Tests;

/// <summary>Exercises resource ownership, dependency graphs and generation publication through public contracts.</summary>
public sealed partial class ResourceManagerTests
{
    private static readonly MemoryPoolId _cpu = new("cpu");

    private static Fixture CreatePlannedFixture() => new(builder => builder.AddSourcePipeline<TestValue, PlannedStage>());

    private static ResourceKey<TestValue> Key(string selector) => new("asset", selector);

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static int UnmanagedSize<T>()
        where T : unmanaged => Unsafe.SizeOf<T>();

    private static void AssertHandleText(ResourceManager manager, ResourceHandle<TestValue> handle, string expected)
    {
        Assert.True(manager.TryAcquireLeaseForTest(handle, out ResourceLease<TestValue>? lease));
        using (lease)
        {
            Assert.Equal(expected, lease!.Value.Text);
        }
    }

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly ServiceProvider _provider;
        private readonly ResourceExecutionHost _execution;
        private readonly AsyncServiceScope _scope;

        internal Fixture(Action<ResourceRegistrationBuilder> configure)
        {
            ServiceCollection services = new();
            services.AddSingleton(Plan);
            services.AddSingleton(Source);
            services.AddSingleton(Runtime);
            services.AddMemoryManagement(options =>
            {
                options.ChunkSizeBytes = 64;
                options.SetBudget(_cpu, 4096, 8192);
            });
            services.AddResources(builder =>
            {
                builder.UseSource<FakeSource>().UseRuntimeDependency<FakeRuntime>("device");
                configure(builder);
            });
            _provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
            _execution = new ResourceExecutionHost(_provider);
            _scope = _provider.CreateAsyncScope();
            Memory = _scope.ServiceProvider.GetRequiredService<IMemoryManager>();
            Manager = _scope.ServiceProvider.GetRequiredService<ResourceManager>();
        }

        internal BuildPlan Plan { get; } = new();

        internal SourceStore Source { get; } = new();

        internal RuntimeState Runtime { get; } = new();

        internal IMemoryManager Memory { get; }

        internal ResourceManager Manager { get; }

        public async ValueTask DisposeAsync()
        {
            await Manager.DisposeAsync();
            await _scope.DisposeAsync();
            await _execution.DisposeAsync();
            await _provider.DisposeAsync();
        }
    }

    private sealed class BuildPlan
    {
        internal Dictionary<string, Func<ResourceBuildContext, CancellationToken, ValueTask<TestValue>>> Builds { get; } = [];

        internal ConcurrentDictionary<string, int> BuildCounts { get; } = new();

        internal ConcurrentQueue<string> Released { get; } = new();

        internal Func<TestValue, ValueTask>? Release { get; set; }
    }

    private sealed class TestValue(string text, TestValue? dependency = null)
    {
        internal string Text { get; } = text;

        internal TestValue? Dependency { get; } = dependency;

        internal bool Released { get; set; }
    }

    private sealed class PlannedStage(BuildPlan plan) : IResourceSourceStage<TestValue>
    {
        public async ValueTask<TestValue> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            plan.BuildCounts.AddOrUpdate(context.Address.Subresource, 1, static (_, count) => count + 1);
            if (plan.Builds.TryGetValue(context.Address.Subresource, out Func<ResourceBuildContext, CancellationToken, ValueTask<TestValue>>? build))
            {
                return await build(context, cancellationToken);
            }

            ResourceSourceSnapshot snapshot = await context.OpenSourceAsync(context.Address.Id, cancellationToken: cancellationToken);
            await using Stream stream = await snapshot.OpenReadAsync(cancellationToken: cancellationToken);
            using StreamReader reader = new(stream);
            return new(await reader.ReadToEndAsync(cancellationToken));
        }

        public async ValueTask ReleaseAsync(TestValue resource)
        {
            if (plan.Release is not null)
            {
                await plan.Release(resource);
            }

            Assert.False(resource.Released);
            resource.Released = true;
            plan.Released.Enqueue(resource.Text);
        }
    }

    private sealed class DocumentValue(ResourceId id, string text)
    {
        public ResourceId Id { get; } = id;

        internal string Text { get; } = text;
    }

    private sealed class DocumentStage(BuildPlan plan) : IResourceSourceStage<DocumentValue>
    {
        public async ValueTask<DocumentValue> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            ResourceSourceSnapshot snapshot = await context.OpenSourceAsync(context.Address.Id, cancellationToken: cancellationToken);
            await using Stream stream = await snapshot.OpenReadAsync(cancellationToken: cancellationToken);
            using StreamReader reader = new(stream);
            return new(context.Address.Id, await reader.ReadToEndAsync(cancellationToken));
        }

        public ValueTask ReleaseAsync(DocumentValue resource)
        {
            plan.Released.Enqueue("document");
            return ValueTask.CompletedTask;
        }
    }

    private sealed class CpuValue(string text, DocumentValue? document = null)
    {
        internal string Text { get; } = text;

        internal DocumentValue? Document { get; } = document;
    }

    private sealed class ImageValue(string text, DocumentValue document)
    {
        internal string Text { get; } = text;

        internal DocumentValue Document { get; } = document;
    }

    private sealed class CpuStage(BuildPlan plan) : IResourceTransform<DocumentValue, CpuValue>
    {
        public ResourceDependencyLifetime InputLifetime => ResourceDependencyLifetime.Build;

        public ResourceAddress GetInput(ResourceAddress output) => output;

        public ValueTask<CpuValue> BuildAsync(DocumentValue input, ResourceBuildContext context, CancellationToken cancellationToken)
            => ValueTask.FromResult(new CpuValue($"decoded:{input.Text}"));

        public ValueTask ReleaseAsync(CpuValue resource)
        {
            plan.Released.Enqueue("cpu");
            return ValueTask.CompletedTask;
        }
    }

    private sealed class UploadStage(BuildPlan plan) : IResourceTransform<CpuValue, TestValue>
    {
        public ResourceDependencyLifetime InputLifetime => ResourceDependencyLifetime.Build;

        public ResourceAddress GetInput(ResourceAddress output) => output;

        public ValueTask<TestValue> BuildAsync(CpuValue input, ResourceBuildContext context, CancellationToken cancellationToken)
            => ValueTask.FromResult(new TestValue($"uploaded:{input.Text}"));

        public ValueTask ReleaseAsync(TestValue resource)
        {
            resource.Released = true;
            plan.Released.Enqueue("gpu");
            return ValueTask.CompletedTask;
        }
    }

    private sealed class MeshProjection : IResourceTransform<DocumentValue, CpuValue>
    {
        public ResourceDependencyLifetime InputLifetime => ResourceDependencyLifetime.Resident;

        public ResourceAddress GetInput(ResourceAddress output) => new(output.Id, variant: "document");

        public ValueTask<CpuValue> BuildAsync(DocumentValue input, ResourceBuildContext context, CancellationToken cancellationToken)
            => ValueTask.FromResult(new CpuValue($"{context.Address.Subresource}:{context.Address.Variant}", input));

        public ValueTask ReleaseAsync(CpuValue resource) => ValueTask.CompletedTask;
    }

    private sealed class ImageProjection : IResourceTransform<DocumentValue, ImageValue>
    {
        public ResourceDependencyLifetime InputLifetime => ResourceDependencyLifetime.Resident;

        public ResourceAddress GetInput(ResourceAddress output) => new(output.Id, variant: "document");

        public ValueTask<ImageValue> BuildAsync(DocumentValue input, ResourceBuildContext context, CancellationToken cancellationToken)
            => ValueTask.FromResult(new ImageValue($"{context.Address.Subresource}:{context.Address.Variant}", input));

        public ValueTask ReleaseAsync(ImageValue resource) => ValueTask.CompletedTask;
    }

    private sealed class SourceStore
    {
        private int _revision;
        private int _opens;

        internal ConcurrentDictionary<ResourceId, SourceEntry> Entries { get; } = new();

        internal int OpenCount => Volatile.Read(ref _opens);

        internal void Set(string id, string text)
        {
            int revision = Interlocked.Increment(ref _revision);
            Entries[new(id)] = new(revision.ToString(System.Globalization.CultureInfo.InvariantCulture), Encoding.UTF8.GetBytes(text));
        }

        internal ResourceSourceSnapshot Open(ResourceId id)
        {
            Interlocked.Increment(ref _opens);
            if (!Entries.TryGetValue(id, out SourceEntry? entry))
            {
                throw new FileNotFoundException(id.Value);
            }

            return new FakeSnapshot(id, entry);
        }
    }

    private sealed record SourceEntry(string Revision, byte[] Bytes);

    private sealed class FakeSource(SourceStore store) : IResourceSource
    {
        public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ValueTask.FromResult(store.Open(id));
        }

        public ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ValueTask.FromResult(store.Entries.TryGetValue(id, out SourceEntry? entry) ? entry.Revision : null);
        }
    }

    private sealed class FakeSnapshot(ResourceId id, SourceEntry entry) : ResourceSourceSnapshot
    {
        public override ResourceId Id => id;

        public override string Revision => entry.Revision;

        public override long? Length => entry.Bytes.Length;

        public override bool CanReadRange => true;

        public override ValueTask<Stream> OpenReadAsync(long offset = 0, long? length = null, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Stream stream = new MemoryStream(entry.Bytes, checked((int)offset), checked((int)(length ?? (entry.Bytes.Length - offset))), false);
            return ValueTask.FromResult(stream);
        }

        public override ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class RuntimeState
    {
        public event EventHandler? Changed;

        internal ResourceRuntimeSnapshot Snapshot { get; private set; } = new(1, true, 0);

        internal void Set(ResourceRuntimeSnapshot snapshot)
        {
            Snapshot = snapshot;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private sealed class FakeRuntime(RuntimeState state) : IResourceRuntimeDependency
    {
        public event EventHandler? Changed
        {
            add => state.Changed += value;
            remove => state.Changed -= value;
        }

        public string Id => "device";

        public ResourceRuntimeSnapshot Snapshot => state.Snapshot;
    }

    private sealed class ServiceCounts
    {
        internal int SourceInstances { get; set; }

        internal int StageInstances { get; set; }

        internal int SourceDisposals { get; set; }

        internal int StageDisposals { get; set; }

        internal bool FailReleaseOnce { get; set; }

        internal int ReleaseAttempts { get; set; }
    }

    private sealed class CountingSource : IResourceSource, IDisposable
    {
        private readonly ServiceCounts _counts;

        public CountingSource(ServiceCounts counts)
        {
            _counts = counts;
            counts.SourceInstances++;
        }

        public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default)
            => ValueTask.FromResult<string?>(null);

        public void Dispose() => _counts.SourceDisposals++;
    }

    private sealed class CountingStage<T>(ServiceCounts counts) : IResourceSourceStage<T>, IDisposable
        where T : class
    {
        private readonly string _id = (++counts.StageInstances).ToString(System.Globalization.CultureInfo.InvariantCulture);

        public ValueTask<T> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            object value = typeof(T) == typeof(TestValue) ? new TestValue(_id) : new CpuValue(_id);
            return ValueTask.FromResult((T)value);
        }

        public ValueTask ReleaseAsync(T resource)
        {
            counts.ReleaseAttempts++;
            if (counts.FailReleaseOnce)
            {
                counts.FailReleaseOnce = false;
                throw new InvalidOperationException("Retry output cleanup.");
            }

            return ValueTask.CompletedTask;
        }

        public void Dispose() => counts.StageDisposals++;
    }
}
