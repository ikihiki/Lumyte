using System.Collections.Concurrent;
using System.Diagnostics.Tracing;
using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks the fixed development profiling contract without a native device.</summary>
[Collection("Drawing profiling")]
public sealed partial class DrawingProfilingTests
{
    private sealed class CompletedSubmission : IGraphicsSubmission
    {
        public SubmissionStatus Status => SubmissionStatus.Completed;

        public ValueTask WaitAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

        public void Dispose()
        {
        }
    }

    private sealed record Event(int Id, object?[] Payload);

    private sealed class Listener : EventListener
    {
        internal Listener(EventKeywords keywords)
        {
            EnableEvents(DrawingProfilingEvents.Log, EventLevel.Informational, keywords);
        }

        internal ConcurrentQueue<Event> Events { get; } = new();

        protected override void OnEventWritten(EventWrittenEventArgs eventData)
        {
            if (eventData.EventSource.Name == "Lumyte-Drawing2D-Profiling")
            {
                Events.Enqueue(new(eventData.EventId, eventData.Payload?.ToArray() ?? []));
            }
        }
    }
}
