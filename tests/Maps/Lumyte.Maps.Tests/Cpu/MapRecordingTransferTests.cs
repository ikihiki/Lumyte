using Lumyte.Tests.Graphics;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Exercises per-element image ownership and host transfer without a native backend.</summary>
public sealed partial class MapRecordingTests
{
    /// <summary>Two mounted maps keep independent borrowed images across transfer and completion.</summary>
    /// <returns>The CPU-only transfer and release checks.</returns>
    [Fact]
    public async Task TiledMapLayersSurviveHostTransferAsync()
    {
        using var device = new Fake3D();
        await CheckTransferAsync(device);
    }
}
