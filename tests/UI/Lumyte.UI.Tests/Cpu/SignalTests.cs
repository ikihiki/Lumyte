using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Xunit;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.CoreCompose;

namespace Lumyte.UI.Tests;

/// <summary>Exercises static argument sources and declaration reconciliation at real surface boundaries.</summary>
public sealed partial class SignalTests
{
    /// <summary>A parent argument update preserves a child's independently replaced declaration type.</summary>
    /// <param name="nested">Whether the reactive parent is below a stable root.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ParentReconstructionUsesCurrentChildDeclarations(bool nested)
    {
        var parentWidth = Signal.Create<float?>(40);
        var showButton = Signal.Create(false);
        int clicks = 0;
        Widget child = Compute<Widget>(() => showButton.Value
            ? Button(key: "child", width: 20, height: 20, onClick: () => clicks++)
            : Rectangle(key: "child", width: 20, height: 20));
        Widget parent = Panel(width: parentWidth)[child];
        using var surface = new UiSurface(nested ? Panel()[parent] : parent);
        surface.SetViewport(new(100));
        surface.UpdateLayout();
        UiElement CurrentParent() => nested ? surface.RootElement.Children[0] : surface.RootElement;
        showButton.Value = true;
        surface.UpdateLayout();
        UiElement button = Assert.IsType<ButtonElement>(CurrentParent().Children[0]);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(2)));
        parentWidth.Value = 60;
        surface.UpdateLayout();
        Assert.Same(button, CurrentParent().Children[0]);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Up, new(2)));
        Assert.Equal(1, clicks);
        showButton.Value = false;
        surface.UpdateLayout();
        parentWidth.Value = 80;
        surface.UpdateLayout();
        Assert.IsType<RectangleElement>(CurrentParent().Children[0]);
        showButton.Value = true;
        parentWidth.Value = 90;
        surface.UpdateLayout();
        Assert.IsType<ButtonElement>(CurrentParent().Children[0]);
    }

    /// <summary>Checks constructing a nested surface does not subscribe the outer builder to its dependencies.</summary>
    [Fact]
    public void NestedSurfaceConstructionKeepsDependenciesIndependent()
    {
        var innerValue = Signal.Create(1);
        int outerBuilds = 0;
        using var surface = new UiSurface(() =>
        {
            outerBuilds++;
            using var nested = new UiSurface(() => Panel(automationName: innerValue.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            return Panel();
        });
        UiSignalRevision revision = surface.SignalRevision;
        innerValue.Value = 2;
        surface.UpdateTree();
        Assert.Equal(1, outerBuilds);
        Assert.Equal(revision, surface.SignalRevision);
    }

    /// <summary>Checks a source reconstructs declarations and preserves a with override and child slots.</summary>
    [Fact]
    public void SourcesReconstructFreshDeclarations()
    {
        var width = Signal.Create<float?>(20);
        CoreCompose.Definitions.Rectangle original = Rectangle(width: width, height: 10);
        using var surface = new UiSurface(Panel()[Button()[Button.Background()[original]]]);
        surface.SetViewport(new(200, 100));
        surface.UpdateLayout();
        width.Value = 40;
        surface.UpdateLayout();
        UiElement rectangleElement = surface.RootElement.Children[0].Children[0];
        CoreCompose.Definitions.Rectangle rectangle = Assert.IsType<CoreCompose.Definitions.Rectangle>(rectangleElement.Widget);
        Assert.NotSame(original, rectangle);
        Assert.Equal(40, rectangle.Width);
        Assert.Equal(Vector2.Zero, rectangleElement.Size);
        Assert.Equal(20, original.Width);
    }

    /// <summary>Checks captured direct reads rebuild dynamic children and release their observers.</summary>
    [Fact]
    public void ConstructionReadsRebuildDynamicChildren()
    {
        var show = Signal.Create(false);
        int builds = 0;
        using var surface = new UiSurface(() =>
        {
            builds++;
            return show.Value ? Panel()[Rectangle(width: 12)] : Panel();
        });
        Assert.Empty(Assert.IsType<CoreCompose.Definitions.Panel>(surface.Root).Children);
        show.Value = true;
        surface.UpdateTree();
        Assert.Single(Assert.IsType<CoreCompose.Definitions.Panel>(surface.Root).Children);
        Assert.Equal(2, builds);
        surface.Dispose();
        show.Value = false;
        Assert.Equal(2, builds);
        Assert.False(show.Value);
    }

    /// <summary>Checks a paused surface still reports every source revision and explicit layout reads latest values.</summary>
    [Fact]
    public void PausedUpdatesPreserveRevisionAndLatestValues()
    {
        var width = Signal.Create<float?>(20);
        using var surface = new UiSurface(Rectangle(width: width));
        surface.SetSignalUpdatesEnabled(false);
        UiSignalRevision initial = surface.SignalRevision;
        width.Value = 30;
        UiSignalRevision changed = surface.SignalRevision;
        width.Value = 40;
        Assert.True(changed.Values > initial.Values);
        Assert.True(surface.SignalRevision.Values > changed.Values);
        Assert.Equal(20, surface.Root.Width);
        surface.SetViewport(new(200, 100));
        surface.UpdateLayout();
        Assert.Equal(40, surface.Root.Width);
    }

    /// <summary>Checks paint-only changes reuse layout/input while size changes invalidate both.</summary>
    [Fact]
    public void PaintChangesReuseInputGeometry()
    {
        var fill = Signal.Create(new SRgba<float>(1, 0, 0, 1));
        var width = Signal.Create<float?>(20);
        using var surface = new UiSurface(Panel()[Rectangle(width: width, fill: fill)]);
        surface.SetViewport(new(200, 100));
        surface.UpdateLayout();
        object? before = surface.InputVersionForWindowing;
        fill.Value = new(0, 1, 0, 1);
        surface.UpdateLayout();
        Assert.Same(before, surface.InputVersionForWindowing);
        width.Value = 30;
        surface.UpdateLayout();
        Assert.NotSame(before, surface.InputVersionForWindowing);
    }

    /// <summary>Checks generated recipes capture and reconstruct deep trees without using the call stack.</summary>
    [Fact]
    public void DeepSignalTreesRebuildOnlyTheLeafWithoutRecursion()
    {
        var width = Signal.Create<float?>(20);
        Lumyte.UI.Widget root = Rectangle(width: width);
        for (int depth = 0; depth < 5000; depth++)
        {
            root = Panel()[root];
        }

        using var surface = new UiSurface(root);
        width.Value = 40;
        surface.UpdateTree();
        UiElement leaf = surface.RootElement;
        while (leaf.Children.Count != 0)
        {
            leaf = Assert.Single(leaf.Children);
        }

        Assert.Equal(40, Assert.IsType<CoreCompose.Definitions.Rectangle>(leaf.Widget).Width);
        Assert.Same(root, surface.Root);
    }

    /// <summary>Checks UI subscriptions remain owned by the surface even when attachment occurs inside a business scope.</summary>
    [Fact]
    public void BusinessScopesDoNotOwnAutomaticUiSubscriptions()
    {
        var width = Signal.Create<float?>(20);
        UiSurface? surface = null;
        using (var business = new SignalScope())
        {
            business.Run(() => surface = new(Rectangle(width: width)));
        }

        using UiSurface connected = surface ?? throw new InvalidOperationException("The test surface was not created.");
        width.Value = 40;
        connected.UpdateTree();
        Assert.Equal(40, connected.Root.Width);
    }

    /// <summary>Checks shutdown can pause a faulted subscription without replacing its original failure.</summary>
    [Fact]
    public void PausingAfterAnEffectFailurePreservesTheOriginalStateError()
    {
        var fail = Signal.Create(false);
        Computed<float?> width = Signal.Computed<float?>(() => fail.Value ? throw new ArithmeticException("source") : 20);
        using var surface = new UiSurface(Rectangle(width: width));
        fail.Value = true;
        Assert.Throws<UiStateUpdateException>(surface.UpdateLayout);
        surface.SetSignalUpdatesEnabled(false);
        UiStateUpdateException error = Assert.Throws<UiStateUpdateException>(surface.UpdateLayout);
        Assert.IsType<ArithmeticException>(error.InnerException);
    }

    /// <summary>Checks generated reconstruction replays with after the argument initial values.</summary>
    [Fact]
    public void WithOverridesArePreserved()
    {
        var width = Signal.Create<float?>(20);
        using var surface = new UiSurface(Rectangle(width: width, with: [rectangle => rectangle.Width = 99]));
        width.Value = 40;
        surface.UpdateTree();
        Assert.Equal(99, surface.Root.Width);
    }

    /// <summary>Checks a reentrant queued declaration owns its observers independently of the applying candidate.</summary>
    [Fact]
    public void ReentrantCandidateTransfersOnlyItsOwnSubscriptions()
    {
        var original = Signal.Create<float?>(10);
        var intermediate = Signal.Create<float?>(20);
        var latest = Signal.Create<float?>(30);
        using var surface = new UiSurface(() => Build(original));
        surface.SetSignalUpdatesEnabled(false);
        surface.Rebuild(() => Build(intermediate, () => surface.Rebuild(() => Build(latest))));
        surface.UpdateTree();
        Assert.Equal(20, Assert.Single(surface.RootElement.Children).Widget.Width);
        surface.UpdateTree();
        surface.SetSignalUpdatesEnabled(true);
        UiSignalRevision revision = surface.SignalRevision;
        original.Value = 11;
        intermediate.Value = 21;
        Assert.Equal(revision, surface.SignalRevision);
        latest.Value = 31;
        surface.UpdateTree();
        Assert.Equal(31, Assert.Single(surface.RootElement.Children).Widget.Width);

        static ReentrantPanel Build(Signal<float?> source, Action? prepared = null)
        {
            var panel = new ReentrantPanel { Prepared = prepared };
            panel.Children.Initialize(Rectangle(width: source));
            return panel;
        }
    }

    /// <summary>Checks unchanged sources retain their observer even after a later candidate fails during observer preparation.</summary>
    [Fact]
    public void FailedCandidateDoesNotDisposeBorrowedObservers()
    {
        var width = Signal.Create<float?>(10);
        using var surface = new UiSurface(Panel()[Rectangle(key: "live", width: width)]);
        UiElement instance = surface.RootElement.Children[0];
        UiElement.SignalObserver? observer = instance.Signals;
        surface.Rebuild(Panel()[Rectangle(key: "live", width: width)]);
        surface.UpdateTree();
        Assert.Same(observer, instance.Signals);
        surface.Rebuild(Panel()[Rectangle(key: "live", width: width), Rectangle(width: UiArgument<float?>.FromSignal(new FailingSource()))]);
        Assert.Throws<ArithmeticException>(surface.UpdateTree);
        Assert.Same(observer, instance.Signals);
        surface.Rebuild(Panel()[Rectangle(key: "live", width: width)]);
        surface.UpdateTree();
        width.Value = 30;
        surface.UpdateTree();
        Assert.Same(instance, surface.RootElement.Children[0]);
        Assert.Equal(30, instance.Widget.Width);
    }

    /// <summary>Checks changes arriving during recording leave the current frame coherent and apply at the next UI boundary.</summary>
    [Fact]
    public void ChangesDuringRecordingDoNotMutateTheAdoptedConfiguration()
    {
        var width = Signal.Create<float?>(20);
        bool changed = false;
        var notifier = new RecordNotifier(() =>
        {
            if (!changed)
            {
                changed = true;
                width.Value = 40;
            }
        });
        using var surface = new UiSurface(Panel()[Rectangle(width: width, height: 10, fill: new SRgba<float>(1, 0, 0, 1)), notifier]);
        surface.SetViewport(new(200, 100));
        var canvas = new Canvas2D();
        canvas.Begin();
        surface.Record(canvas);
        _ = canvas.End();
        Assert.Equal(20, surface.RootElement.Children[0].Size.X);
        Assert.Equal(20, surface.RootElement.Children[0].Widget.Width);
        Assert.NotEqual(surface.SignalRevision, surface.CommittedSignalRevision);
        surface.UpdateLayout();
        Assert.Equal(40, surface.RootElement.Children[0].Widget.Width);
        Assert.Equal(surface.SignalRevision, surface.CommittedSignalRevision);
        canvas.Begin();
        surface.Record(canvas);
        _ = canvas.End();
        Assert.Equal(40, surface.RootElement.Children[0].Size.X);
    }
}
