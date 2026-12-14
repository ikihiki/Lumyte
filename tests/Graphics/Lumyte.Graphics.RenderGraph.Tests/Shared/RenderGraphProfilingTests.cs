using System.Collections.Concurrent;
using System.Diagnostics.Tracing;
using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Exercises the actual graph EventSource with real recording and lifetime boundaries.</summary>
[Collection("Graph profiling events")]
public sealed partial class RenderGraphProfilingTests
{
    private sealed class RetryLifetime : IGraphicsPipelineLifetime
    {
        private bool _disposalFailed;

        internal bool CancelValidation { get; set; }

        internal bool FailDisposal { get; init; }

        public void Validate()
        {
            if (CancelValidation)
            {
                throw new OperationCanceledException("profile-transfer");
            }
        }

        public void Dispose()
        {
            if (FailDisposal && !_disposalFailed)
            {
                _disposalFailed = true;
                throw new InvalidOperationException("profile-cleanup");
            }
        }
    }

    /// <summary>Captures only the provider under test without reaching through friend assembly access.</summary>
    private sealed class Capture : EventListener
    {
        private readonly EventKeywords _keywords;
        private bool _ready;

        internal Capture(long keywords)
        {
            _keywords = (EventKeywords)keywords;
            _ready = true;
            foreach (EventSource source in EventSource.GetSources())
            {
                Enable(source);
            }
        }

        internal ConcurrentQueue<Entry> Entries { get; } = new();

        protected override void OnEventSourceCreated(EventSource eventSource)
        {
            if (_ready)
            {
                Enable(eventSource);
            }
        }

        protected override void OnEventWritten(EventWrittenEventArgs eventData)
            => Entries.Enqueue(new(eventData.EventId, eventData.PayloadNames?.ToArray() ?? [], eventData.Payload?.ToArray() ?? []));

        private void Enable(EventSource source)
        {
            if (source.Name == "Lumyte-RenderGraph-Profiling")
            {
                EnableEvents(source, EventLevel.Informational, _keywords);
            }
        }
    }

    private sealed record Entry(int Id, string[] Names, object?[] Values)
    {
        internal long Number(string name) => Convert.ToInt64(Values[Array.IndexOf(Names, name)]);

        internal Guid Guid(string name) => (Guid)Values[Array.IndexOf(Names, name)]!;
    }
}
