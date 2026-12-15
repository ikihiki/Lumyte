using System.Reflection;
using Xunit;

namespace Lumyte.Resources.Tests;

/// <summary>Verifies exact CLR type identity throughout resource selection and dependency validation.</summary>
public sealed partial class ResourceTypeIdentityTests
{
    private static readonly ResourceAddress _address = new(new ResourceId("asset"));

    private static Task<object> AcquireFromTypeAsync(ResourceManager manager, Type type)
    {
        MethodInfo method = typeof(ResourceTypeIdentityTests).GetMethod(nameof(AcquireTypedAsync), BindingFlags.NonPublic | BindingFlags.Static)!;
        return (Task<object>)method.MakeGenericMethod(type).Invoke(null, [manager])!;
    }

    private static async Task<object> AcquireTypedAsync<T>(ResourceManager manager)
        where T : class
    {
        using ResourceLease<T> lease = await manager.AcquireLeaseForTestAsync(new ResourceKey<T>(_address));
        return lease.Value;
    }

    private sealed class Pipeline(Type outputType, Type? inputType = null) : IResourceStage
    {
        public Type OutputType => outputType;

        public Type? InputType => inputType;

        public ValueTask<object> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            Assert.Equal(OutputType.TypeHandle, context.OutputTypeHandle);
            return ValueTask.FromResult(Activator.CreateInstance(OutputType)!);
        }

        public ValueTask ReleaseAsync(object resource) => ValueTask.CompletedTask;
    }

    private sealed class UnusedSource : IResourceSource
    {
        public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default)
            => ValueTask.FromResult<string?>(null);
    }
}
