using System.Reflection;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.UI.Application.Tests;

/// <summary>Checks indexed shared target lookup against live layout, ownership and publication.</summary>
public sealed partial class SharedLookupTests
{
    private static Func<UiSharedElementKey, UiElement?> Lookup(UiPageVisualFlight flight) => typeof(UiPageVisualFlight).GetMethod("ResolveTarget", BindingFlags.Instance | BindingFlags.NonPublic)!.CreateDelegate<Func<UiSharedElementKey, UiElement?>>(flight);

    private static Func<IReadOnlySet<UiElement>> Exclusions(UiPageVisualFlight flight) => typeof(UiPageVisualFlight).GetMethod("ResolveTargets", BindingFlags.Instance | BindingFlags.NonPublic)!.CreateDelegate<Func<IReadOnlySet<UiElement>>>(flight);

    private static void Select(UiPageVisualFlight flight, params UiSharedElementKey[] keys)
    {
        var selected = (HashSet<UiSharedElementKey>)typeof(UiPageVisualFlight).GetField("_sharedKeys", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(flight)!;
        selected.UnionWith(keys);
    }

    private sealed class Host : IUiVisualHost
    {
        public bool CanPresent => true;

        public UiMotionOptions Motion { get; } = new();

        public bool Record(UiElement widget, DrawingCanvas2D canvas) => false;
    }
}
