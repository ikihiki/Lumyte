using System.Diagnostics;
using System.Diagnostics.Tracing;

namespace Lumyte.Graphics.Pipelines;

[EventSource(Name = "Lumyte-Graphics-Allocation-Profiling")]
internal sealed class GraphicsAllocationProfiling : EventSource
{
    private static long _identity;

    private GraphicsAllocationProfiling()
    {
    }

    internal static GraphicsAllocationProfiling Log { get; } = new();

    [Event(1, Level = EventLevel.Informational)]
    public void Owner(long owner, long parent, string origin) => WriteEvent(1, owner, parent, origin);

    [Event(2, Level = EventLevel.Informational)]
    public void Request(long slot, long owner, string element, int memory, ulong count, long elementBytes) => WriteEvent(2, slot, owner, element, memory, count, elementBytes);

    [Event(3, Level = EventLevel.Informational)]
    public void Acquire(long slot, int reason, ulong count, ulong previousCapacity, double milliseconds) => WriteEvent(3, slot, reason, count, previousCapacity, milliseconds);

    [Event(4, Level = EventLevel.Informational)]
    public void Released(long slot, ulong capacity, string caller) => WriteEvent(4, slot, capacity, caller);

    [Event(5, Level = EventLevel.Informational)]
    public void OwnerReleased(long owner, bool close, string caller) => WriteEvent(5, owner, close, caller);

    [Event(6, Level = EventLevel.Informational)]
    public void UnownedCreated(string name, string kind, string allocation, string scope, double milliseconds) => WriteEvent(6, name, kind, allocation, scope, milliseconds);

    [Event(7, Level = EventLevel.Informational)]
    public void PacketPageCreated(string element, ulong count, long bytes) => WriteEvent(7, element, count, bytes);

    [Event(8, Level = EventLevel.Informational)]
    public void PacketPrepared(int pages, int records) => WriteEvent(8, pages, records);

    [Event(9, Level = EventLevel.Informational)]
    public void PacketRecorded(int records, int draws) => WriteEvent(9, records, draws);

    [Event(10, Level = EventLevel.Informational)]
    public void PacketBatchRecorded(int pages, int batchDraws, int pageDraws, int cohortCount, long residentBytes) => WriteEvent(10, pages, batchDraws, pageDraws, cohortCount, residentBytes);

    [Event(11, Level = EventLevel.Informational)]
    public void PacketBatchCreated(int pages, int records, long bytes) => WriteEvent(11, (object[])[pages, records, bytes]);

    [Event(12, Level = EventLevel.Informational)]
    public void PacketCompactBatchCreated(int pages, int records, long bytes) => WriteEvent(12, (object[])[pages, records, bytes]);

    [NonEvent]
    internal static long Identity() => Interlocked.Increment(ref _identity);

    [NonEvent]
    internal static string Caller() => string.Join(" <- ", new StackTrace(1, false).GetFrames().Take(6).Select(frame => $"{frame.GetMethod()?.DeclaringType?.Name}.{frame.GetMethod()?.Name}"));
}
