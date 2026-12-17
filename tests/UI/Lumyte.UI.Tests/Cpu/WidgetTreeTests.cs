using Lumyte.Composition;
using Xunit;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.CoreCompose;

namespace Lumyte.UI.Tests;

/// <summary>Tests fixed content construction, ownership and one-time initialization through generated APIs.</summary>
public sealed partial class WidgetTreeTests
{
    /// <summary>Checks arbitrary component-owned groups share ownership and independent one-time assignments.</summary>
    [Fact]
    public void ComponentDefinedGroupsUseTheSameOwnershipRules()
    {
        var root = new DecoratedPanel();
        CoreCompose.Definitions.Panel content = Panel();
        CoreCompose.Definitions.Panel foreground = Panel();
        root.Children.Initialize(content);
        Assert.Throws<ArgumentException>(() => root.Foreground.Initialize(content));
        Assert.Throws<ArgumentException>(() => root.Foreground.Initialize(root));
        root.Foreground.Initialize(foreground);
        root.Embeddeds.Initialize(Panel(), Panel());
        Assert.True(foreground.HasDeclarationParent);
        Assert.All(root.Embeddeds, child => Assert.True(child.HasDeclarationParent));
        Assert.Throws<InvalidOperationException>(() => root.Foreground.Initialize());
        Assert.NotSame(root.Children, root.Foreground);
        Assert.NotSame(root.Foreground, root.Embeddeds);
    }

    /// <summary>Checks component capacities are validated before adoption and failed initialization can be retried.</summary>
    [Fact]
    public void ComponentDefinedGroupsHaveIndependentCapacities()
    {
        var root = new DecoratedPanel();
        CoreCompose.Definitions.Panel first = Panel();
        CoreCompose.Definitions.Panel second = Panel();
        Assert.Throws<ArgumentException>(() => root.Foreground.Initialize(first, second));
        Assert.False(first.HasDeclarationParent);
        Assert.False(second.HasDeclarationParent);
        root.Foreground.Initialize(first);
        root.Embeddeds.Initialize(second);
        Assert.True(first.HasDeclarationParent);
        Assert.True(second.HasDeclarationParent);
    }

    /// <summary>Checks connection and disposal visit custom groups while preserving their storage and ownership.</summary>
    [Fact]
    public void SurfaceLifetimeIncludesAllRegisteredGroups()
    {
        var root = new DecoratedPanel();
        CoreCompose.Definitions.Panel foreground = Panel();
        root.Foreground.Initialize(foreground);
        using var surface = new UiSurface(root);
        CoreCompose.Definitions.Panel embedded = Panel();
        root.Embeddeds.Initialize(embedded);
        Assert.Throws<ArgumentException>(() => foreground.Children.Initialize(root));
        surface.Dispose();
        using var nextSurface = new UiSurface(root);
        Assert.Same(root, nextSurface.Root);
        Assert.True(embedded.HasDeclarationParent);
        Assert.Throws<InvalidOperationException>(() => root.Embeddeds.Initialize());
    }

    /// <summary>Checks normal and background content share one ownership tree.</summary>
    [Fact]
    public void GeneratedCompositionInitializesNormalAndBackgroundContent()
    {
        CoreCompose.Definitions.Panel content = Panel();
        CoreCompose.Definitions.Panel background = Panel();
        Lumyte.UI.Controls.Compose.Definitions.Button button = Button()[content, Button.Background()[background]];
        CoreCompose.Definitions.Panel root = Panel()[button];
        Assert.True(button.HasDeclarationParent);
        Assert.True(content.HasDeclarationParent);
        Assert.True(background.HasDeclarationParent);
        Assert.Same(content, Assert.Single(button.Children));
        Assert.Same(background, Assert.Single(button.BackgroundChildren));
        Assert.NotSame(Panel(), Panel());
    }

    /// <summary>Checks the public child collection is sealed, owner-created and cannot be replaced.</summary>
    [Fact]
    public void ContentUsesOnlyOwnerCreatedDedicatedStorage()
    {
        Assert.True(typeof(WidgetChildren).IsSealed);
        Assert.Empty(typeof(WidgetChildren).GetConstructors());
        Assert.Null(typeof(CoreCompose.Definitions.Panel).GetProperty(nameof(CoreCompose.Definitions.Panel.Children))!.SetMethod);
        Assert.Null(typeof(Lumyte.UI.Controls.Compose.Definitions.Button).GetProperty(nameof(Lumyte.UI.Controls.Compose.Definitions.Button.BackgroundChildren))!.SetMethod);
        Assert.IsAssignableFrom<ICompositionContent<Widget>>(Panel().Children);
        Assert.False((object)Panel().Children is IList<Widget>);
    }

    /// <summary>Checks constructor actions and derived panels use the same fixed child storage.</summary>
    [Fact]
    public void ActionsAndCustomPanelsCanInitializeContentOnce()
    {
        CoreCompose.Definitions.Panel child = Panel();
        CoreCompose.Definitions.Panel root = Panel(with: [panel => panel.Children.Initialize(child)]);
        Assert.True(child.HasDeclarationParent);
        Assert.Throws<InvalidOperationException>(() => root.Children.Initialize());
        var custom = new CustomPanel();
        custom.Children.Initialize(Panel());
        Assert.True(Assert.Single(custom.Children).HasDeclarationParent);
    }

    /// <summary>Checks caller arrays are copied, preserving order without accepting arbitrary list implementations.</summary>
    [Fact]
    public void InputArraysAreCopiedAndOrderingIsFixed()
    {
        CoreCompose.Definitions.Panel first = Panel();
        CoreCompose.Definitions.Panel second = Panel();
        Widget[] input = [first, second];
        CoreCompose.Definitions.Panel root = Panel()[input];
        input[0] = Panel();
        Assert.Same(first, root.Children[0]);
        Assert.Equal(new Widget[] { first, second }, root.Children);
        Assert.Throws<InvalidOperationException>(() => root.Children.Initialize(second, first));
        Assert.Same(first, root.Children[0]);
        Assert.True(first.HasDeclarationParent);
    }

    /// <summary>Checks all later assignments fail, including identical, empty and null input.</summary>
    [Fact]
    public void EverySecondInitializationIsRejected()
    {
        CoreCompose.Definitions.Panel child = Panel();
        CoreCompose.Definitions.Panel root = Panel()[child];
        Assert.Throws<InvalidOperationException>(() => root[child]);
        Assert.Throws<InvalidOperationException>(() => root.Children.Initialize());
        Assert.Throws<InvalidOperationException>(() => root.Children.Initialize(null!));
        Assert.Same(child, Assert.Single(root.Children));
        Assert.True(child.HasDeclarationParent);
    }

    /// <summary>Checks even a successful empty initialization consumes the assignment.</summary>
    [Fact]
    public void EmptyInitializationIsFinal()
    {
        CoreCompose.Definitions.Panel root = Panel()[Array.Empty<Widget>()];
        Assert.Empty(root.Children);
        Assert.Throws<InvalidOperationException>(() => root.Children.Initialize(Panel()));
        Lumyte.UI.Controls.Compose.Definitions.Button button = Button()[Button.Background()[Array.Empty<Widget>()]];
        Assert.Throws<InvalidOperationException>(() => button[Button.Background()[Panel()]]);
    }

    /// <summary>Checks failed validation leaves the collection uninitialized and every candidate unowned.</summary>
    [Fact]
    public void FailedInitializationCanBeRetriedWithoutPartialAdoption()
    {
        CoreCompose.Definitions.Panel root = Panel();
        CoreCompose.Definitions.Panel child = Panel();
        Assert.Throws<ArgumentNullException>(() => root.Children.Initialize(null!));
        Assert.Throws<ArgumentException>(() => root.Children.Initialize(child, null!));
        Assert.Throws<ArgumentException>(() => root.Children.Initialize(child, child));
        Assert.Empty(root.Children);
        Assert.False(child.HasDeclarationParent);
        root.Children.Initialize(child);
        Assert.True(child.HasDeclarationParent);
    }

    /// <summary>Checks acyclic sharing between parents while rejecting cycles and duplicate use within one parent.</summary>
    [Fact]
    public void OwnershipAndCyclesRemainValidated()
    {
        CoreCompose.Definitions.Panel child = Panel();
        CoreCompose.Definitions.Panel root = Panel()[child];
        Assert.Throws<ArgumentException>(() => child.Children.Initialize(root));
        Assert.Throws<ArgumentException>(() => child.Children.Initialize(child));
        CoreCompose.Definitions.Panel other = Panel();
        other.Children.Initialize(child);
        Lumyte.UI.Controls.Compose.Definitions.Button button = Button()[Panel()];
        Assert.Throws<ArgumentException>(() => button[Button.Background()[button.Children[0]]]);
        Assert.Same(child, Assert.Single(other.Children));
        Assert.Empty(child.Children);
        Assert.Empty(button.BackgroundChildren);
    }

    /// <summary>Checks the Button content limit and independent one-time background initialization.</summary>
    [Fact]
    public void ContentAndBackgroundHaveIndependentOneTimeAssignments()
    {
        Lumyte.UI.Controls.Compose.Definitions.Button button = Button();
        Assert.Throws<ArgumentException>(() => button.Children.Initialize(Panel(), Panel()));
        CoreCompose.Definitions.Panel content = Panel();
        _ = button[content];
        _ = button[Button.Background()[Panel(), Panel()]];
        Assert.Same(content, Assert.Single(button.Children));
        Assert.Equal(2, button.BackgroundChildren.Count);
        Assert.Throws<InvalidOperationException>(() => button[Button.Background()[Panel()]]);
        Assert.Throws<InvalidOperationException>(() => button[Panel()]);
    }

    /// <summary>Checks a later failed slot does not roll back earlier successful normal content or slots.</summary>
    [Fact]
    public void MixedConstructionRetainsEarlierSuccessfulAssignments()
    {
        Lumyte.UI.Controls.Compose.Definitions.Button button = Button();
        CoreCompose.Definitions.Panel content = Panel();
        CoreCompose.Definitions.Panel first = Panel();
        CoreCompose.Definitions.Panel later = Panel();
        Assert.Throws<InvalidOperationException>(() => button[content, Button.Background()[first], Button.Background()[later]]);
        Assert.Same(content, Assert.Single(button.Children));
        Assert.Same(first, Assert.Single(button.BackgroundChildren));
        Assert.False(later.HasDeclarationParent);
    }

    /// <summary>Checks a captured slot can share passive declarations between independent targets.</summary>
    [Fact]
    public void SlotSnapshotsSupportIndependentTargets()
    {
        CoreCompose.Definitions.Panel child = Panel();
        Widget[] input = [child];
        CompositionSlotAssignment<Lumyte.UI.Controls.Compose.Definitions.Button> slot = Button.Background()[input];
        input[0] = Panel();
        Lumyte.UI.Controls.Compose.Definitions.Button first = Button()[slot];
        Lumyte.UI.Controls.Compose.Definitions.Button second = Button();
        _ = second[slot];
        Assert.True(child.HasDeclarationParent);
        Assert.Same(child, Assert.Single(second.BackgroundChildren));
        using var firstSurface = new UiSurface(first);
        using var secondSurface = new UiSurface(second);
        Assert.NotSame(firstSurface.RootElement.Children[0], secondSurface.RootElement.Children[0]);
    }
}
