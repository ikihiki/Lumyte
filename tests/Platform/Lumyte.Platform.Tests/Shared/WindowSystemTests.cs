using Lumyte.Windowing;

namespace Lumyte.Platform.Tests;

/// <summary>Verifies optional management, presentation geometry and native ownership.</summary>
public sealed partial class WindowSystemTests
{
    private static void Pump(TestPlatform platform, WindowSystem system)
    {
        system.Update();
        platform.PumpEvents();
        system.Update();
    }
}
