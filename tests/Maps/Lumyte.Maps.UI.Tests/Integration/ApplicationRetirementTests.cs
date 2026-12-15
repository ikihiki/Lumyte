using Lumyte.Memory.DependencyInjection;
using Lumyte.Resources;
using Lumyte.Resources.DependencyInjection;
using Lumyte.UI.Application;
using Lumyte.UI.Application.Headless;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Lumyte.Maps.UI.Tests;

/// <summary>Exercises the actual application turn, content quiescence and held resource retirement boundary.</summary>
public sealed partial class ApplicationRetirementTests
{
    /// <summary>Retirement cannot make a quiescent content producer eligible for Advance again.</summary>
    /// <param name="mode">Fixed, finite, or spatial session construction.</param>
    /// <returns>The real headless application shutdown oracle.</returns>
    [Trait("Execution", "Integration")]
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task QuiescenceStaysStableWhileRetirementOwnsHeldCleanupAsync(int mode)
    {
        var stage = new ReleaseState(mode == 2 ? "retirement/extra" : "retirement/0/0/0");
        var adopted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var checkedRetirement = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        UiApplicationBuilder builder = UiApplication.CreateBuilder().UseHeadless(new() { ClientSize = new(128, 64) });
        builder.Services.AddMemoryManagement();
        builder.Services.AddSingleton(stage);
        builder.Services.AddSingleton(new Source());
        builder.Services.AddResources(resources => resources.UseSource<Source>().AddSourcePipeline<MapTileContent, HeldStage>());
        Content? content = null;
        builder.UseContent(services => content = new(services.GetRequiredService<ResourceManager>(), stage, mode, adopted, checkedRetirement));
        await using UiApplication app = builder.Build();
        Task running = app.RunAsync();
        try
        {
            await adopted.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Task stopping = app.StopAsync();
            await stage.ReleaseEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await checkedRetirement.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.True(content!.QuiescentDuringRetire);
            Assert.Equal(0, content.AdvancesDuringRetire);
            Assert.Null(app.Failure);
            Assert.False(stopping.IsCompleted);
            stage.AllowRelease.TrySetResult();
            await stopping.WaitAsync(TimeSpan.FromSeconds(5));
            await running.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(UiApplicationState.Stopped, app.State);
            Assert.Null(app.Failure);
            Assert.Equal(mode == 2 ? 2 : 1, stage.Releases);
            Assert.Equal(content.Owner, content.RetireOwner);
        }
        finally
        {
            stage.AllowRelease.TrySetResult();
        }
    }
}
