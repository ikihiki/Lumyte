namespace Lumyte.UI.Application.Navigation.Tests;

/// <summary>Checks optional business effects follow page activation cleanup while shared values survive.</summary>
public sealed partial class SignalLifetimeTests
{
    private sealed class Resource(Action release) : IDisposable
    {
        public void Dispose() => release();
    }
}
