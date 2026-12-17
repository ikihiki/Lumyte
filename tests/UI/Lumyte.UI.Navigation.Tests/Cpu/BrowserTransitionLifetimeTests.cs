using Xunit;
using static Lumyte.UI.CoreCompose;

namespace Lumyte.UI.Navigation.Tests;

/// <summary>Checks scope retention at the visual boundary without any browser or graphics backend.</summary>
public sealed partial class BrowserTransitionLifetimeTests
{
    /// <summary>Visual completion, history replacement, skip and shutdown release each page exactly once.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Fact]
    public async Task PageLeaseSurvivesFlightThenHistoryAndShutdownDisposeExactlyOnceAsync()
    {
        var provider = new PageProvider();
        UiPageKey<UiNoArgs> home = provider.Register("/", (_, _) => new(Panel()));
        UiPageKey<UiNoArgs> next = provider.Register("/details", (_, _) => new(Panel()));
        var host = new Host();
        var navigation = new UiNavigator(provider, host);
        void Commit(UiNavigationRequest request)
        {
            for (int stage = 0; stage < 6; stage++)
            {
                navigation.Advance();
            }

            Assert.True(request.Completion.IsCompletedSuccessfully);
        }

        async Task Settle(UiNavigationRequest request, int disposed)
        {
            Commit(request);
            Assert.Equal(UiNavigationStatus.Committed, (await request.Completion).Status);
            Assert.False(request.VisualCompletion.IsCompleted);
            Assert.Equal(disposed, provider.Activations.Sum(page => page.Disposals));
            Assert.Equal(UiNavigationPhase.Animating, navigation.CaptureSnapshot().Phase);
            host.Current.Complete();
            await request.VisualCompletion;
            navigation.Advance();
            Assert.Equal(UiNavigationPhase.Idle, navigation.CaptureSnapshot().Phase);
        }

        await Settle(navigation.RequestNavigate(home, default), 0);
        await Settle(navigation.RequestNavigate(next, default), 0);
        Assert.Equal(1, provider.Activations[0].Disposals);
        await Settle(navigation.RequestBack(), 1);
        Assert.Equal(1, provider.Activations[1].Disposals);
        UiNavigationRequest forward = navigation.RequestForward();
        Commit(forward);
        Assert.Equal(UiNavigationStatus.Committed, (await forward.Completion).Status);
        Assert.Equal(0, provider.Activations[2].Disposals);
        forward.SkipAnimation();
        host.Current.Complete(skipped: true);
        Assert.Equal(new(UiVisualTransitionStatus.Skipped, "skipped-by-request"), await forward.VisualCompletion);
        navigation.Advance();
        Assert.Equal(1, provider.Activations[2].Disposals);
        navigation.BeginStop();
        await navigation.RetireAsync();
        await navigation.ReleaseAsync();
        Assert.Equal(4, provider.Activations.Count);
        Assert.All(provider.Activations, page => Assert.Equal(1, page.Disposals));
    }
}
