using System.Diagnostics.Tracing;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks shared command-buffer storage under painter-order and visibility changes.</summary>
public sealed partial class SceneRasterizationGpuTests
{
    private sealed class PacketEvents : EventListener
    {
        internal int Prepared { get; private set; }

        internal int Pages { get; private set; }

        protected override void OnEventSourceCreated(EventSource source)
        {
            if (source.Name == "Lumyte-Graphics-Allocation-Profiling")
            {
                EnableEvents(source, EventLevel.Informational, EventKeywords.All);
            }
        }

        protected override void OnEventWritten(EventWrittenEventArgs data)
        {
            if (data.EventName == "PacketPrepared")
            {
                Prepared++;
            }
            else if (data.EventName == "PacketPageCreated")
            {
                Pages++;
            }
        }
    }
}
