using System.Runtime.ExceptionServices;
using System.Runtime.Versioning;
using Lumyte.Input.Abstractions;
using Xunit;

namespace Lumyte.Platform.Tests;

/// <summary>Verifies native Windows resources on an STA thread when Windows is available.</summary>
[SupportedOSPlatform("windows10.0.17763")]
[Trait("Execution", "Integration")]
public sealed partial class WindowsNativeTests
{
    [SupportedOSPlatform("windows10.0.17763")]
    private static void RunSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if (!thread.Join(TimeSpan.FromSeconds(20)))
        {
            throw new TimeoutException("Native STA test did not finish.");
        }

        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }

    private sealed class DeviceRegistry : IInputDeviceRegistry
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
