using Lumyte.Input.Abstractions;
using Lumyte.Input.Processing;

namespace Lumyte.Input.Advanced.Tests;

/// <summary>Verifies input retention and cleanup when processing operations fail.</summary>
public sealed partial class ProcessingFailureTests
{
    private sealed class TestSource(params TestDevice[] devices) : IInputSource
    {
        private IInputDeviceRegistry? _registry;

        public List<InputDeviceId> Ids { get; } = new();

        public bool DisconnectFirst { get; set; }

        public bool FailUpdate { get; set; }

        public bool FailShutdown { get; set; }

        public void Initialize(IInputDeviceRegistry registry)
        {
            _registry = registry;
            foreach (TestDevice device in devices)
            {
                Ids.Add(registry.RegisterDevice(device));
                device.Enqueue(new FocusData(true));
            }
        }

        public void Update()
        {
            if (DisconnectFirst)
            {
                DisconnectFirst = false;
                _registry!.UnregisterDevice(Ids[0]);
            }

            if (FailUpdate)
            {
                throw new InvalidOperationException("Source update failed.");
            }
        }

        public void Shutdown()
        {
            if (FailShutdown)
            {
                throw new InvalidOperationException("Source shutdown failed.");
            }
        }

        public void Dispose()
        {
        }
    }

    private sealed class TestDevice(string name) : IInputDevice
    {
        private readonly List<InputData> _queue = new();

        public InputDeviceDescriptor Descriptor { get; } = new(InputDeviceKind.Touch, name, InputDeviceIdentityKind.Physical);

        public bool FailDrain { get; set; }

        public int DrainCount { get; private set; }

        public int DisposeCount { get; private set; }

        public void Enqueue(InputData data) => _queue.Add(data);

        public IReadOnlyList<InputData> DrainEvents()
        {
            DrainCount++;
            if (FailDrain)
            {
                throw new InvalidOperationException("Device acquisition failed.");
            }

            InputData[] result = _queue.ToArray();
            _queue.Clear();
            return result;
        }

        public void Dispose() => DisposeCount++;
    }

    private sealed class FailingGenerator : IVirtualDeviceGenerator
    {
        private readonly TouchControllerGenerator _inner = new();

        public bool FailGenerate { get; set; }

        public bool FailReset { get; set; }

        public IReadOnlyList<InputData> Generate(InputDeviceId origin, IReadOnlyList<InputData> data, TimeSpan now)
        {
            if (FailGenerate)
            {
                throw new InvalidOperationException("Generation failed.");
            }

            return _inner.Generate(origin, data, now);
        }

        public void Reset(InputDeviceId origin, TimeSpan now)
        {
            if (FailReset)
            {
                throw new InvalidOperationException("Generator reset failed.");
            }

            _inner.Reset(origin, now);
        }
    }

    private sealed class ProbeProcessor : IDeviceDataProcessor
    {
        public List<TimeSpan> ProcessTimes { get; } = new();

        public bool FailProcessOnce { get; set; }

        public bool FailResetOnce { get; set; }

        public int FailOnProcessCall { get; set; }

        public IReadOnlyList<InputData> Process(IReadOnlyList<InputData> data, TimeSpan now)
        {
            ProcessTimes.Add(now);
            if (FailProcessOnce || ProcessTimes.Count == FailOnProcessCall)
            {
                FailProcessOnce = false;
                throw new InvalidOperationException("Processing failed.");
            }

            return data;
        }

        public void Reset()
        {
            if (FailResetOnce)
            {
                FailResetOnce = false;
                throw new InvalidOperationException("Processor reset failed.");
            }
        }
    }
}
