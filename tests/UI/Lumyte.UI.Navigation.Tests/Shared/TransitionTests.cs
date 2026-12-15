namespace Lumyte.UI.Navigation.Tests;

/// <summary>Checks rejected, canceled and retained transitions against the real standard host.</summary>
public sealed partial class TransitionTests
{
    private sealed class Guard(Func<UiPageLeaveContext, UiPageLeaveDecision> check) : IUiPageLeaveGuard
    {
        public ValueTask<UiPageLeaveDecision> CanLeaveAsync(UiPageLeaveContext context, CancellationToken cancellationToken) => new(check(context));
    }
}
