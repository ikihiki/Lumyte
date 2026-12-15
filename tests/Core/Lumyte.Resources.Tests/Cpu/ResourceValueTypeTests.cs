using Lumyte.Memory;
using Xunit;

namespace Lumyte.Resources.Tests;

/// <summary>Verifies value outputs preserve generation ownership.</summary>
public sealed partial class ResourceValueTypeTests
{
    /// <summary>Zero is a valid owned value and is not confused with an absent generation output.</summary>
    /// <returns>Completion of value construction and release.</returns>
    [Fact]
    public async Task DefaultScalarValueIsPublishedAndReleasedAsync()
    {
        await using MemoryManager memory = new();
        var stage = new ScalarStage();
        await using ResourceManager manager = new("zero", new UnusedSource(), [stage], memory, new InlineRuntime());
        using ResourceReference<int> reference = await manager.RetainAsync(new ResourceKey<int>("zero"));
        using ResourceLease<int> lease = reference.Pin();
        Assert.Equal(0, lease.Value);
        Assert.True(lease.IsUsable);
        lease.Dispose();
        reference.Dispose();

        Assert.Equal(1, await manager.TrimAsync());
        Assert.Equal(1, stage.Releases);
    }

    /// <summary>Only closed, nonnullable values that can be retained as objects may enter a pipeline.</summary>
    /// <param name="invalidType">The unsupported input or output type.</param>
    /// <returns>Completion of the memory manager's lifetime.</returns>
    [Theory]
    [InlineData(typeof(void))]
    [InlineData(typeof(Span<byte>))]
    [InlineData(typeof(int?))]
    [InlineData(typeof(List<>))]
    public async Task InvalidInputAndOutputTypesAreRejectedAsync(Type invalidType)
    {
        await using MemoryManager memory = new();
        var runtime = new InlineRuntime();
        ArgumentException outputError = Assert.Throws<ArgumentException>(() => new ResourceManager(
            "output", new UnusedSource(), [new InvalidStage(invalidType)], memory, runtime));
        ArgumentException inputError = Assert.Throws<ArgumentException>(() => new ResourceManager(
            "input", new UnusedSource(), [new InvalidStage(typeof(object), invalidType)], memory, runtime));
        Assert.Contains("nonnullable", outputError.Message, StringComparison.Ordinal);
        Assert.Contains("nonnullable", inputError.Message, StringComparison.Ordinal);
    }
}
