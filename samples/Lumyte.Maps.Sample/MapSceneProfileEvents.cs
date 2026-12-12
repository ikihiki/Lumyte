using System.Diagnostics.Tracing;

namespace Lumyte.Maps.Sample;

[EventSource(Name = "Lumyte-Maps-Scene-Profiling")]
internal sealed class MapSceneProfileEvents : EventSource
{
    internal static readonly MapSceneProfileEvents Log = new();

    [Event(1, Level = EventLevel.Informational)]
    public void Phase(string phase) => WriteEvent(1, phase);

    [Event(2, Level = EventLevel.Informational)]
    public void FrameBegin(string phase, int index) => WriteEvent(2, phase, index);

    [Event(3, Level = EventLevel.Informational)]
    public void FrameEnd(string phase, int index) => WriteEvent(3, phase, index);

    [Event(4, Level = EventLevel.Informational)]
    public void RenderBegin(string phase, int index) => WriteEvent(4, phase, index);

    [Event(5, Level = EventLevel.Informational)]
    public void RenderEnd(string phase, int index) => WriteEvent(5, phase, index);
}
