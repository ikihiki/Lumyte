using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Resources.Graphics.Tests;

/// <summary>Verifies shader loading, device recovery and graph-owned resource generations.</summary>
public sealed partial class ShaderResourceTests
{
    /// <summary>Direct loading leaves streams open and uses the same binary format as managed loading.</summary>
    /// <returns>Completion of the direct load and cancellation checks.</returns>
    [Fact]
    public async Task DirectLoadingSupportsSyncAsyncAndCancellationAsync()
    {
        byte[] binary = Artifact().GetBinary();
        using var input = new MemoryStream(binary);
        Assert.Equal(binary, ShaderArtifact.Load(input).GetBinary());
        input.Position = 0;
        Assert.Equal(binary, (await ShaderArtifact.LoadAsync(input)).GetBinary());
        Assert.True(input.CanRead);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ShaderArtifact.LoadAsync(input, cancellation.Token).AsTask());
    }
}
