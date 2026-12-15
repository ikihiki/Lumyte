using Lumyte.Input.Abstractions;
using Lumyte.Input.Processing;

namespace Lumyte.Input.Advanced.Tests;

/// <summary>Verifies processing snapshots and time advancement across allocation optimizations.</summary>
public sealed partial class ProcessingOptimizationTests
{
    private sealed class QueuedDevice : IInputDevice
    {
        private readonly Queue<IReadOnlyList<InputData>> _batches = new();

        public InputDeviceDescriptor Descriptor { get; } = new(InputDeviceKind.Controller, "test", InputDeviceIdentityKind.Physical);

        public void Enqueue(params InputData[] data) => _batches.Enqueue(data);

        public IReadOnlyList<InputData> DrainEvents() => _batches.TryDequeue(out IReadOnlyList<InputData>? data) ? data : Array.Empty<InputData>();

        public void Dispose()
        {
        }
    }

    private sealed class FailOnceProcessor : IDeviceDataProcessor
    {
        private bool _fail = true;

        public IReadOnlyList<InputData> Process(IReadOnlyList<InputData> data, TimeSpan now)
        {
            if (_fail)
            {
                _fail = false;
                throw new InvalidOperationException("The first attempt fails.");
            }

            return data;
        }

        public void Reset()
        {
        }
    }
}
