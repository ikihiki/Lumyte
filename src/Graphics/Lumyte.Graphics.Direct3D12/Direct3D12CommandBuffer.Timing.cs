namespace Lumyte.Graphics.Direct3D12;

internal sealed unsafe partial class Direct3D12CommandBuffer
{
    private List<string>? _timingNames;
    private int _timingDropped;

    private void MarkGpuTiming(string name)
    {
        if (_timingNames is not { } names || names[^1] == name)
        {
            return;
        }

        if (names.Count >= 16383)
        {
            _timingDropped++;
            return;
        }

        _owner.Check(NativeMethods.CommandsTimingMark(Native));
        names.Add(name);
    }

    private sealed record TimingSection(string Name, double StartMilliseconds, double DurationMilliseconds);
}
