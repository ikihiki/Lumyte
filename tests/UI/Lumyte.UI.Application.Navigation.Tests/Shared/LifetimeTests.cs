using Lumyte.UI.Navigation;

namespace Lumyte.UI.Application.Navigation.Tests;

/// <summary>Exercises actual DI scopes through standard host navigation and shutdown.</summary>
public sealed partial class LifetimeTests
{
    private sealed class RejectGuard : IUiPageLeaveGuard
    {
        internal int Calls { get; private set; }

        public ValueTask<UiPageLeaveDecision> CanLeaveAsync(UiPageLeaveContext context, CancellationToken cancellationToken)
        {
            Calls++;
            return ValueTask.FromResult(new UiPageLeaveDecision(false, "unsaved"));
        }
    }
}
