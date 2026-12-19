using Lumyte.Input.Abstractions;
using Lumyte.Tests.Input;
using Xunit;

namespace Lumyte.Tests.Fakes;

/// <summary>Checks acquisition fidelity and registry ownership independently of UI, native input and production state processing.</summary>
public sealed class FakeInputTests
{
    /// <summary>Pending batches are copied, stable across retries, and committed only in order.</summary>
    [Fact]
    public void BatchesAreImmutableAndAcknowledgmentsAreOrdered()
    {
        using var registry = new Registry();
        using var source = new FakeInput(InputDeviceKind.Keyboard, InputDeviceKind.Mouse);
        source.Initialize(registry);
        InputWindowId window = new(Guid.NewGuid());
        (int Device, InputWindowId? Window, InputData Data)[] events = [(0, window, new KeyData(Key.A, true, false))];
        source.Add(events);
        events[0] = (1, window, new KeyData(Key.B, true, false));
        InputEventBatch first = Assert.IsType<InputEventBatch>(source.PeekEvents());
        Assert.Same(first, source.PeekEvents());
        Assert.Equal(Key.A, Assert.IsType<KeyData>(Assert.Single(first.Events).Data).Key);
        source.Add();
        Assert.Throws<ArgumentException>(() => source.CommitEvents(first.Id + 1));
        Assert.Same(first, source.PeekEvents());
        source.CommitEvents(first.Id);
        source.CommitEvents(first.Id);
        Assert.Equal(1, source.Acks);
        InputEventBatch empty = Assert.IsType<InputEventBatch>(source.PeekEvents());
        Assert.Empty(empty.Events);
        Assert.Equal(first.CapturedThrough, empty.CapturedThrough);
        source.CommitEvents(empty.Id);
        Assert.Equal(2, source.Acks);
        Assert.Null(source.PeekEvents());
    }

    /// <summary>Shutdown preserves pending final input without reclaiming registry-owned devices.</summary>
    [Fact]
    public void ShutdownPreservesPendingInputAndRegistryOwnership()
    {
        using var registry = new Registry();
        using var source = new FakeInput(InputDeviceKind.Keyboard);
        source.Initialize(registry);
        source.Add((0, null, new FocusData(true)));
        InputEventBatch batch = Assert.IsType<InputEventBatch>(source.PeekEvents());
        source.Shutdown();
        Assert.Same(batch, source.PeekEvents());
        Assert.Throws<InvalidOperationException>(() => source.Add());
        source.CommitEvents(batch.Id);
        source.Dispose();
        Assert.Equal(0, source.DeviceDisposals);
        registry.Dispose();
        Assert.Equal(1, source.DeviceDisposals);
    }

    /// <summary>Abort explicitly discards pending acquisition without taking device disposal ownership.</summary>
    [Fact]
    public void AbortStopsAcquisitionAndDiscardsPendingBatches()
    {
        using var registry = new Registry();
        using var source = new FakeInput(InputDeviceKind.Mouse);
        source.Initialize(registry);
        source.Add((0, null, new MouseMoveData(new(2, 3))));
        source.AbortEvents();
        source.AbortEvents();
        Assert.True(source.Aborted);
        Assert.Null(source.PeekEvents());
        Assert.Throws<InvalidOperationException>(() => source.Add());
        Assert.Equal(0, source.DeviceDisposals);
    }

    /// <summary>Only a rejected device stays source-owned when registration fails partway through.</summary>
    [Fact]
    public void RegistrationFailureDoesNotDisposeAcceptedDevices()
    {
        using var registry = new Registry { RejectAt = 2 };
        using var source = new FakeInput(InputDeviceKind.Keyboard, InputDeviceKind.Mouse);
        Assert.Throws<ArithmeticException>(() => source.Initialize(registry));
        Assert.Single(source.Devices);
        Assert.Equal(1, source.DeviceDisposals);
        source.Dispose();
        Assert.Equal(1, source.DeviceDisposals);
        registry.Dispose();
        Assert.Equal(2, source.DeviceDisposals);
    }

    /// <summary>Invalid acquisition does not consume a batch or cause identity before successful publication.</summary>
    /// <param name="invalidWindow">Whether the second event has an invalid window rather than device index.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailedAcquisitionDoesNotPublishPartialEvents(bool invalidWindow)
    {
        using var registry = new Registry();
        using var source = new FakeInput(InputDeviceKind.Keyboard);
        source.Initialize(registry);
        InputWindowId? window = invalidWindow ? new InputWindowId(Guid.Empty) : null;
        Assert.ThrowsAny<ArgumentException>(() => source.Add((0, null, new FocusData(true)), (invalidWindow ? 0 : 99, window, new KeyData(Key.A, true, false))));
        Assert.Null(source.PeekEvents());
        source.Add((0, null, new KeyData(Key.B, true, false)));
        InputEventBatch batch = Assert.IsType<InputEventBatch>(source.PeekEvents());
        Assert.Equal(1UL, batch.Id);
        Assert.Equal(1UL, batch.CapturedThrough);
        Assert.Equal(1UL, Assert.Single(batch.Events).CaptureSequence);
    }

    /// <summary>Descriptor order is copied and cannot silently change after fixture construction.</summary>
    [Fact]
    public void DeviceKindsAreCopiedBeforeInitialization()
    {
        InputDeviceKind[] kinds = [InputDeviceKind.Keyboard];
        using var source = new FakeInput(kinds);
        kinds[0] = InputDeviceKind.Mouse;
        using var registry = new Registry();
        source.Initialize(registry);
        Assert.Equal(InputDeviceKind.Keyboard, Assert.Single(registry.Devices).Descriptor.Kind);
    }

    /// <summary>A mistaken polling path cannot silently bypass acquisition ordering.</summary>
    [Fact]
    public void OrderedDevicesRejectPerDevicePolling()
    {
        using var registry = new Registry();
        using var source = new FakeInput(InputDeviceKind.Keyboard);
        source.Initialize(registry);
        Assert.Throws<InvalidOperationException>(() => Assert.Single(registry.Devices).DrainEvents());
    }

    private sealed class Registry : IInputDeviceRegistry, IDisposable
    {
        internal List<IInputDevice> Devices { get; } = [];

        internal int RejectAt { get; init; }

        public InputDeviceId RegisterDevice(IInputDevice device)
        {
            if (Devices.Count + 1 == RejectAt)
            {
                throw new ArithmeticException("registration rejected");
            }

            Devices.Add(device);
            return new((ulong)Devices.Count);
        }

        public void UnregisterDevice(InputDeviceId device) => throw new NotSupportedException();

        public void Dispose()
        {
            foreach (IInputDevice device in Devices)
            {
                device.Dispose();
            }

            Devices.Clear();
        }
    }
}
