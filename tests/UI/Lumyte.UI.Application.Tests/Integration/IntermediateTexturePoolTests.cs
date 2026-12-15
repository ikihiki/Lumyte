using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.UI.Application.Tests;

/// <summary>Checks actual presenter frames return intermediate resources only after their complete lifetime.</summary>
public sealed partial class IntermediateTexturePoolTests
{
    /// <summary>Checks late completion races cannot repopulate or double-release a retired pool.</summary>
    /// <returns>The verification.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task ConcurrentFrameReturnsAndRetirementReleaseEveryTargetOnceAsync()
    {
        for (int iteration = 0; iteration < 20; iteration++)
        {
            var factory = new Factory();
            using var pool = new UiIntermediateTexturePool(factory.Create);
            UiHostPresenter.Frame[] frames = Enumerable.Range(0, 8).Select(_ => new UiHostPresenter.Frame(Guid.Empty) { Intermediate = pool.Rent(10, 10, TextureFormat.Rgba8Srgb) }).ToArray();
            await Task.WhenAll(frames.Select(frame => Task.Run(frame.Dispose)).Append(Task.Run(pool.Dispose)));
            Assert.Equal(0, pool.IdleCount);
            Assert.All(factory.Created, texture =>
            {
                Assert.Equal(1, texture.Disposals);
                Assert.Equal(1, texture.View!.Disposals);
            });
        }
    }
}
