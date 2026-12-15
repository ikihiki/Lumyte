using Lumyte.Memory;

namespace Lumyte.Resources.Tests;

/// <summary>Exercises real source descriptors through manager-owned streaming jobs.</summary>
public sealed partial class ResourceSourceStreamingTests
{
    private sealed class Stage : IResourceSourceStage<Factory>
    {
        public async ValueTask<Factory> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            ResourceSourceSnapshot snapshot = await context.OpenSourceAsync(context.Address.Id, ResourceDependencyLifetime.Resident, cancellationToken);
            return new(snapshot);
        }

        public ValueTask ReleaseAsync(Factory resource) => ValueTask.CompletedTask;
    }

    private sealed class Factory(ResourceSourceSnapshot snapshot) : IResourceStream<byte>
    {
        public async ValueTask<IResourceStreamReader<byte>> OpenReaderAsync(ResourceStreamOptions options, IMemoryScope memory, CancellationToken cancellationToken = default)
            => new Reader(await snapshot.OpenReadAsync(cancellationToken: cancellationToken));
    }

    private sealed class Reader(Stream input) : IResourceStreamReader<byte>
    {
        public bool CanSeek => input.CanSeek;

        public ValueTask<int> ReadAsync(Memory<byte> destination, CancellationToken cancellationToken = default) => input.ReadAsync(destination, cancellationToken);

        public ValueTask SeekAsync(ulong elementOffset, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            input.Seek(checked((long)elementOffset), SeekOrigin.Begin);
            return ValueTask.CompletedTask;
        }

        public ValueTask DisposeAsync() => input.DisposeAsync();
    }
}
