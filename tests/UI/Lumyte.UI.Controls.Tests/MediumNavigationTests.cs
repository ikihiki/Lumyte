using Lumyte.Input.Abstractions;
using Xunit;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.CoreCompose;

namespace Lumyte.UI.Controls.Tests;

/// <summary>Exercises bounded navigation using actual button input.</summary>
public sealed class MediumNavigationTests
{
    /// <summary>The current breadcrumb is inert; ancestor activation reports the copied key.</summary>
    [Fact]
    public void BreadcrumbUsesCopiedAncestorsOnly()
    {
        NavigationItem[] items = [new("home", "Home"), new("current", "Current")];
        string? requested = null;
        using UiSurface surface = Mount(Breadcrumb(items: items, itemTemplate: _ => SizedBox(width: 30, height: 24), onNavigate: key => requested = key));
        items[0] = new("changed", "Changed");
        Activate(surface, 0);
        Assert.Equal("home", requested);
        Assert.False(surface.TryFocus(surface.RootElement.Children[0].Children[1]));
        Assert.Equal("home", ((BreadcrumbElement)surface.RootElement).Items[0].Key);
    }

    /// <summary>Even an enormous page count realizes only a finite button window.</summary>
    [Fact]
    public void PaginationBoundsItsRealizedWindow()
    {
        using UiSurface surface = Mount(Pages(int.MaxValue, int.MaxValue - 1));
        Assert.Equal(int.MaxValue - 1, ((PaginationElement)surface.RootElement).PageIndex);
        Assert.Equal(9, surface.RootElement.Children[0].Children.Count);
    }

    /// <summary>An empty page set has no page selection or enabled actions.</summary>
    [Fact]
    public void PaginationHandlesEmptyResults()
    {
        using UiSurface surface = Mount(Pages(0, 0));
        Assert.Equal(-1, ((PaginationElement)surface.RootElement).PageIndex);
        Assert.Equal(2, surface.RootElement.Children[0].Children.Count);
        Assert.All(surface.RootElement.Children[0].Children, child => Assert.False(surface.TryFocus(child)));
    }

    /// <summary>Next navigation accepts once; a replacement silently clamps to the new range.</summary>
    [Fact]
    public void PaginationAdoptionDoesNotEchoChanges()
    {
        var changes = new List<int>();
        using UiSurface surface = Mount(Pages(3, 0, changes.Add));
        Activate(surface, surface.RootElement.Children[0].Children.Count - 1);
        surface.UpdateLayout();
        Assert.Equal(1, ((PaginationElement)surface.RootElement).PageIndex);
        surface.Rebuild(Pages(1, 20, changes.Add));
        surface.UpdateLayout();
        Assert.Equal(0, ((PaginationElement)surface.RootElement).PageIndex);
        Assert.Equal(new[] { 1 }, changes);
    }

    /// <summary>Step presentation distinguishes current and previous steps, with optional future navigation.</summary>
    [Fact]
    public void StepperOwnsSelectionButNotWorkflowValidation()
    {
        var states = new List<StepContext>();
        NavigationItem[] items = [new("a", "A"), new("b", "B"), new("c", "C")];
        using UiSurface surface = Mount(Stepper(items: items, stepIndex: 1, allowFutureNavigation: false, stepTemplate: state =>
        {
            states.Add(state);
            return SizedBox(width: 30, height: 24);
        }));
        Assert.True(states[0].IsCompleted);
        Assert.True(states[1].IsCurrent);
        Assert.False(surface.TryFocus(surface.RootElement.Children[0].Children[2]));
        Activate(surface, 0);
        surface.UpdateLayout();
        Assert.Equal(0, ((StepperElement)surface.RootElement).StepIndex);
    }

    /// <summary>Duplicate navigation identities fail before adoption.</summary>
    [Fact]
    public void NavigationRejectsDuplicateKeys()
    {
        NavigationItem[] items = [new("a", "A"), new("a", "B")];
        Assert.Throws<ArgumentException>(() => Mount(Breadcrumb(items: items, itemTemplate: _ => SizedBox())));
        Assert.Throws<ArgumentException>(() => Mount(Stepper(items: items, stepTemplate: _ => SizedBox())));
    }

    /// <summary>Recipe groups use ordinary widgets and do not run dismissal automatically.</summary>
    [Fact]
    public void ToolbarStatusAndBannerUseOrdinaryContent()
    {
        int dismissed = 0;
        using UiSurface toolbar = Mount(ControlRecipes.Toolbar(Button(onClick: () => dismissed++)));
        using UiSurface status = Mount(ControlRecipes.StatusBar(SizedBox(width: 40, height: 20)));
        using UiSurface banner = Mount(ControlRecipes.Alert(SizedBox(width: 40, height: 20), dismiss: Button(width: 24, height: 24, onClick: () => dismissed++)));
        Assert.Equal(0, dismissed);
        Assert.Equal(UiRole.Group, toolbar.RootElement.Widget.Role);
        Assert.Equal(UiRole.Group, status.RootElement.Widget.Role);
        Assert.True(banner.TryFocus(banner.RootElement.Children[^1]));
        banner.Dispatch(new UiKeyInput(Key.Enter, true));
        banner.Dispatch(new UiKeyInput(Key.Enter, false));
        Assert.Equal(1, dismissed);
        Assert.True(banner.RootElement.Widget.IsVisible);
    }

    /// <summary>Negative counts and an invalid page window fail declaration validation.</summary>
    [Fact]
    public void PaginationRejectsInvalidBounds()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Mount(Pages(-1, 0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => Mount(Pages(1, -1)));
        Compose.Definitions.Pagination declaration = Pages(10, 0);
        declaration.VisiblePages = 32;
        Assert.Throws<ArgumentOutOfRangeException>(() => Mount(declaration));
    }

    /// <summary>An empty step sequence has no selection or active children.</summary>
    [Fact]
    public void EmptyStepperHasNoSelection()
    {
        using UiSurface surface = Mount(Stepper(stepTemplate: _ => SizedBox()));
        Assert.Equal(-1, ((StepperElement)surface.RootElement).StepIndex);
        Assert.Empty(surface.RootElement.Children[0].Children);
    }

    private static Compose.Definitions.Pagination Pages(int count, int index, Action<int>? changed = null) => Pagination(pageCount: count, pageIndex: index, pageTemplate: _ => SizedBox(width: 24, height: 24), previousContent: () => SizedBox(width: 24, height: 24), nextContent: () => SizedBox(width: 24, height: 24), onPageChanged: changed);

    private static UiSurface Mount(Widget widget)
    {
        var surface = new UiSurface(widget);
        surface.SetViewport(new(600, 100));
        surface.UpdateLayout();
        return surface;
    }

    private static void Activate(UiSurface surface, int index)
    {
        Assert.True(surface.TryFocus(surface.RootElement.Children[0].Children[index]));
        surface.Dispatch(new UiKeyInput(Key.Enter, true));
        surface.Dispatch(new UiKeyInput(Key.Enter, false));
    }
}
