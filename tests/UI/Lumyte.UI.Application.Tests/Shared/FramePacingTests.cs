namespace Lumyte.UI.Application.Tests;

/// <summary>Checks fixed frame deadlines and wakeups without depending on OS timer accuracy.</summary>
public sealed partial class FramePacingTests
{
    private sealed class Clock : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Interlocked.Read(ref _ticks);

        internal void Advance(TimeSpan time) => Interlocked.Add(ref _ticks, time.Ticks);
    }
}
