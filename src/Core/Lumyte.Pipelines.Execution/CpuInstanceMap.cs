namespace Lumyte.Pipelines.Execution;

internal sealed class CpuInstanceMap(int count)
{
    private readonly object _owner = new();
    private readonly ICpuSlot?[] _slots = new ICpuSlot?[count];

    internal ICpuSlot[] Slots => _slots.Where(slot => slot is not null).Cast<ICpuSlot>().ToArray();

    internal CpuSlot<T> Get<T>(int index) => (CpuSlot<T>)(_slots[index] ??= new CpuSlot<T>(_owner, index));

    internal ICpuSlot At(int index) => _slots[index] ?? throw new InvalidOperationException("Missing activation slot.");
}
