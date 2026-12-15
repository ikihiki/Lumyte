using System.Runtime.Versioning;
using Lumyte.Input.Abstractions;
using Lumyte.Platform.Linux;
using Xunit;

namespace Lumyte.Platform.Tests;

/// <summary>Verifies real X11 windows on a display or Xvfb.</summary>
[SupportedOSPlatform("linux")]
[Trait("Execution", "Integration")]
public sealed partial class LinuxNativeTests
{
    private static void PumpUntil(LinuxPlatform platform, Func<bool> ready)
    {
        long deadline = Environment.TickCount64 + 3000;
        while (!ready() && Environment.TickCount64 < deadline)
        {
            platform.PumpEvents();
            Thread.Sleep(1);
        }

        Assert.True(ready());
    }

    private sealed class Registry : IInputDeviceRegistry
    {
        public List<IInputDevice> Devices { get; } = [];

        public InputDeviceId RegisterDevice(IInputDevice device)
        {
            Devices.Add(device);
            return new InputDeviceId((ulong)Devices.Count);
        }

        public void UnregisterDevice(InputDeviceId device)
        {
        }
    }
}
