using Lumyte.UI.Application.Headless;
using Xunit;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

namespace Lumyte.UI.Application.Tests;

/// <summary>Integration context is surface-owned, not ambient and not stored on user declarations.</summary>
public sealed partial class RootEnvironmentTests
{
    /// <summary>Initial, discarded, committed, root-signal and bare rebuild paths retain the same borrowed environment.</summary>
    /// <returns>The verification.</returns>
    [Fact]
    public async Task StagedCandidatesAndRootSignalsKeepWindowEnvironmentAsync()
    {
        var probe = new Probe();
        var participant = new Participant();
        var content = new Content(probe);
        UiApplicationBuilder builder = UiApplication.CreateBuilder().UseHeadless().Configure(new() { FrameInterval = TimeSpan.FromMilliseconds(1) });
        builder.Participants.Add(_ => participant);
        builder.UseContent(_ => content);
        await using UiApplication app = builder.Build();
        Task running = app.RunAsync();
        await WaitAsync(app, () => app.State == UiApplicationState.Running);
        Task exercise = await app.Dispatcher.InvokeAsync(() => ExerciseAsync(content, probe));
        await exercise.WaitAsync(TimeSpan.FromSeconds(10));
        await app.Dispatcher.InvokeAsync(() =>
        {
            Assert.True(probe.Contexts.Count >= 7);
            Assert.All(probe.Contexts, item => Assert.Same(participant.Values[content.Window!.Id], item));
        });
        await app.StopAsync().WaitAsync(TimeSpan.FromSeconds(10));
        await running.WaitAsync(TimeSpan.FromSeconds(10));
    }

    /// <summary>A shared passive root is never mutated with window context or reused as global service identity.</summary>
    /// <returns>The verification.</returns>
    [Fact]
    public async Task SharedDeclarationReceivesIndependentWindowEnvironmentsAsync()
    {
        var probe = new Probe();
        Widget root = new Function(probe);
        var participant = new Participant();
        UiApplicationBuilder builder = UiApplication.CreateBuilder().UseHeadless().Configure(new() { FrameInterval = TimeSpan.FromMilliseconds(1) });
        builder.Participants.Add(_ => participant);
        builder.UseWindows(_ => [Compose.Window("main", "Main", root: _ => root), Compose.Window("child", "Child", root: _ => root)]);
        await using UiApplication app = builder.Build();
        Task running = app.RunAsync();
        await WaitAsync(app, () => app.State == UiApplicationState.Running);
        await app.Dispatcher.InvokeAsync(() =>
        {
            Assert.Null(root.ProvidedContexts);
            Assert.Equal(2, participant.Values.Count);
            Assert.Equal(2, probe.Contexts.Distinct(ReferenceEqualityComparer.Instance).Count());
        });
        await app.StopAsync().WaitAsync(TimeSpan.FromSeconds(10));
        await running.WaitAsync(TimeSpan.FromSeconds(10));
    }
}
