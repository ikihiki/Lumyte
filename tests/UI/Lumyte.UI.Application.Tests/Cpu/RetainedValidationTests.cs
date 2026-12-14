using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI.Application.Headless;
using Lumyte.UI.Windowing;
using Xunit;
using static Lumyte.UI.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

namespace Lumyte.UI.Application.Tests;

/// <summary>Checks retained CPU commands preserve fresh frame receipts and dependency invalidation.</summary>
public sealed partial class RetainedValidationTests
{
    /// <summary>Checks later validation cannot leave earlier recorded surfaces stale.</summary>
    /// <param name="applyImmediately">Whether the callback itself publishes the mutation.</param>
    /// <returns>The verification.</returns>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LaterValidationRevisitsEarlierSurfacesAsync(bool applyImmediately)
    {
        using UiSurface first = Surface(Rectangle(fill: new SRgba<float>(1, 0, 0, 1)));
        using UiSurface second = Surface(Panel());
        UiHostedDrawingSource source = Source();
        await using IUiWindowPresentation one = await source.PreparePresentationAsync(View(source), first, default);
        await using IUiWindowPresentation two = await source.PreparePresentationAsync(View(source) with { Window = new(source.SourceId, 2) }, second, default);
        _ = Frame(source);
        bool change = true;
        source.ValidateSurface = surface =>
        {
            if (ReferenceEquals(surface, second) && change)
            {
                change = false;
                first.Rebuild(Rectangle(fill: new SRgba<float>(0, 1, 0, 1)));
                if (applyImmediately)
                {
                    first.UpdateTree();
                }
            }
        };
        Assert.Equal(new SRgba<float>(0, 1, 0, 1), Color(Frame(source).Single()));
    }

    /// <summary>Checks exceptions and nonconvergent callbacks release the unfinished frame.</summary>
    /// <param name="throwImmediately">Whether validation throws instead of continuously enqueueing a new root.</param>
    /// <returns>The verification.</returns>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FailedValidationReleasesFrameAsync(bool throwImmediately)
    {
        using UiSurface surface = Surface(Panel());
        UiHostedDrawingSource source = Source();
        await using IUiWindowPresentation presentation = await source.PreparePresentationAsync(View(source), surface, default);
        source.ValidateSurface = value =>
        {
            if (throwImmediately)
            {
                throw new InvalidOperationException("validation");
            }

            value.Rebuild(Panel());
        };
        Assert.Throws<InvalidOperationException>(() => source.RecordRetainedFrame(0));
        source.ValidateSurface = null;
        _ = Frame(source);
        Assert.True(presentation.DisposeAsync().IsCompletedSuccessfully);
    }

    /// <summary>Checks reactive editors are checked after Compute publishes the current subtree.</summary>
    /// <returns>The verification.</returns>
    [Fact]
    public async Task ComputedEditorsAreValidatedOnMountedSurfacesAsync()
    {
        var show = Signal.Create(false);
        using UiSurface surface = Surface(Compute<Widget>(() => show.Value ? new Lumyte.UI.TextEditing.Compose.Definitions.TextBox() : Panel()));
        await using UiApplication app = UiApplication.CreateBuilder().UseHeadless().UseRoot(_ => Panel()).Build();
        UiHostedDrawingSource source = Source();
        source.ValidateSurface = app.ValidateEditors;
        await using IUiWindowPresentation presentation = await source.PreparePresentationAsync(View(source), surface, default);
        _ = Frame(source);
        show.Value = true;
        Assert.Equal("invalid-editor", Assert.Throws<UiApplicationException>(() => source.RecordRetainedFrame(0)).Code);
        show.Value = false;
        _ = Frame(source);
    }

    /// <summary>Checks validation callback signal updates are applied before recording or cache comparison.</summary>
    /// <returns>The verification.</returns>
    [Fact]
    public async Task ValidationAppliesItsOwnSignalMutationAsync()
    {
        var color = Signal.Create(new SRgba<float>(1, 0, 0, 1));
        using UiSurface surface = Surface(Rectangle(fill: color));
        UiHostedDrawingSource source = Source();
        await using IUiWindowPresentation presentation = await source.PreparePresentationAsync(View(source), surface, default);
        _ = Frame(source);
        source.ValidateSurface = _ => color.Value = new(0, 1, 0, 1);
        Assert.Equal(new SRgba<float>(0, 1, 0, 1), Color(Frame(source).Single()));
    }

    /// <summary>Checks staged candidate recording validates the post-callback tree too.</summary>
    /// <returns>The verification.</returns>
    [Fact]
    public async Task StagedValidationAppliesQueuedRebuildAsync()
    {
        using UiSurface surface = Surface(Panel());
        UiHostedDrawingSource source = Source();
        bool change = true;
        source.ValidateSurface = value =>
        {
            if (change)
            {
                change = false;
                value.Rebuild(Rectangle(fill: new SRgba<float>(0, 1, 0, 1)));
            }
        };
        source.PrepareCandidate = (commands, _) =>
        {
            Assert.Equal(new SRgba<float>(0, 1, 0, 1), Color(((IDrawingSceneSource2D)commands).Entries.SelectMany(entry => entry.Content.Commands).Single()));
            return ValueTask.CompletedTask;
        };
        await using IUiStagedWindowPresentation staged = source.BeginReplacement(null, View(source), surface);
        await staged.PrepareAsync(default);
        Assert.True(staged.TryValidateCommit(out _));
        await staged.DiscardAsync(default);
    }

    /// <summary>Checks unknown visual hosts perform dynamic drawing on every retained capture.</summary>
    /// <returns>The verification.</returns>
    [Fact]
    public async Task UnknownVisualHostsRemainLiveAsync()
    {
        using UiSurface surface = Surface(Rectangle());
        var host = new DynamicHost();
        surface.VisualHost = host;
        UiHostedDrawingSource source = Source();
        await using IUiWindowPresentation presentation = await source.PreparePresentationAsync(View(source), surface, default);
        _ = Frame(source);
        _ = Frame(source);
        Assert.Equal(2, host.Calls);
    }

    /// <summary>Checks an exception after recording starts releases the frame before the next attempt.</summary>
    /// <returns>The verification.</returns>
    [Fact]
    public async Task RecordingExceptionsReleaseTheFrameAsync()
    {
        using UiSurface surface = Surface(new CustomPanel(() => throw new ArithmeticException("record")));
        UiHostedDrawingSource source = Source();
        await using IUiWindowPresentation presentation = await source.PreparePresentationAsync(View(source), surface, default);
        Assert.Throws<ArithmeticException>(() => source.RecordRetainedFrame(0));
        surface.Rebuild(Panel());
        _ = Frame(source);
        Assert.True(presentation.DisposeAsync().IsCompletedSuccessfully);
    }

    /// <summary>Checks staged preparation borrows a snapshot only through its asynchronous callback.</summary>
    /// <returns>The verification.</returns>
    [Fact]
    public async Task CandidateSnapshotLivesThroughPreparationAsync()
    {
        using UiSurface surface = Surface(Rectangle());
        UiHostedDrawingSource source = Source();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        DrawingSnapshot2D? observed = null;
        source.PrepareCandidate = async (snapshot, _) =>
        {
            observed = snapshot;
            entered.SetResult();
            await release.Task;
            Assert.Single(((IDrawingSceneSource2D)snapshot).Entries);
        };
        await using IUiStagedWindowPresentation staged = source.BeginReplacement(null, View(source), surface);
        Task preparing = staged.PrepareAsync(default).AsTask();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.NotNull(observed);
        release.SetResult();
        await preparing;
        Assert.Throws<ObjectDisposedException>(() => ((IDrawingSceneSource2D)observed).Entries);
        await staged.DiscardAsync(default);
    }
}
