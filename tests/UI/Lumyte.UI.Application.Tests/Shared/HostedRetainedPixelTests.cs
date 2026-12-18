namespace Lumyte.UI.Application.Tests;

/// <summary>Checks retained hosted placements and visual ownership without a native device.</summary>
public sealed partial class HostedRetainedCommandTests
{
    private sealed class Reservation : IDisposable
    {
        internal bool Released { get; private set; }

        public void Dispose() => Released = true;
    }
}
