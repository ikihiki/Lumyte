using System.Diagnostics.Tracing;

namespace Lumyte.Graphics.Text.Parley;

// Opt-in trace events avoid file I/O or per-range allocations when tracing is off.
[EventSource(Name = "Lumyte-Text-Parley-Unicode")]
internal sealed class ParleyUnicodeContextProfiling : EventSource
{
    private ParleyUnicodeContextProfiling()
    {
    }

    internal static ParleyUnicodeContextProfiling Log { get; } = new();

    [Event(1, Level = EventLevel.Informational)]
    public void Context(int operation, long fontBytes, long registrations, long cacheHits, long evictions, int contexts, int activeContexts, long retainedFontBytes)
        => WriteEvent(1, operation, fontBytes, registrations, cacheHits, evictions, contexts, activeContexts, retainedFontBytes);
}
