using System.Collections.Concurrent;
using System.Diagnostics.Tracing;
using System.Numerics;
using Xunit;
using static Lumyte.UI.Compose;

namespace Lumyte.UI.Tests;

/// <summary>Checks the standard UI profiling contract without an external collector.</summary>
[Collection("UI profiling")]
public sealed partial class ProfilingTests
{
    private static long Counter(Capture listener, int id)
    {
        EventWrittenEventArgs[] counters = listener.Events.Where(e => e.EventId == 3 && (int)e.Payload![5]! == id).ToArray();
        Assert.NotEmpty(counters);
        return counters.Sum(e => (long)e.Payload![6]!);
    }

    private sealed class FailureWidget : Definitions.Widget
    {
        internal Exception? LayoutFailure { get; set; }

        internal bool RefreshFailure { get; set; }

        internal bool InputFailure { get; set; }

        protected override UiElement CreateElement() => new FailureElement(this);
    }

    private sealed class FailureElement(FailureWidget widget) : UiElement<FailureWidget>(widget)
    {
        protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
        {
            if (Widget.LayoutFailure is { } failure)
            {
                throw failure;
            }

            return constraints.Constrain(Vector2.Zero);
        }

        protected override IEnumerable<UiElement> GetInputChildren() =>
            Widget.RefreshFailure ? throw new InvalidOperationException("refresh") : Array.Empty<UiElement>();

        protected override UiInputResult OnInput(in UiInputContext context) =>
            Widget.InputFailure ? throw new InvalidOperationException("input") : UiInputResult.Unhandled;
    }

    private sealed class Capture : EventListener
    {
        internal Capture(EventKeywords keywords)
        {
            EnableEvents(UiProfiling.Log, EventLevel.Informational, keywords);
        }

        internal ConcurrentQueue<EventWrittenEventArgs> Events { get; } = new();

        protected override void OnEventWritten(EventWrittenEventArgs eventData)
        {
            if (eventData.EventSource.Name == "Lumyte-UI-Profiling")
            {
                Events.Enqueue(eventData);
            }
        }
    }
}
