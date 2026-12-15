using System.Numerics;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

namespace Lumyte.UI.Tests;

/// <summary>Checks host ambient context survives component-owned refresh and projected viewport adoption.</summary>
public sealed partial class OwnedContentAmbientMergeTests
{
    private sealed class Host(UiContextKey<string> key, bool viewport) : Widget
    {
        internal UiContextKey<string> ContextKey { get; } = key;

        internal override bool RequiresViewportPreparation => viewport;

        protected override UiElement CreateElement() => new HostElement(this);
    }

    private sealed class HostElement(Host widget) : UiElement<Host>(widget)
    {
        private bool _viewportRequested;

        internal string? AcceptedValue { get; private set; }

        internal UiSurface? PreparedSurface { get; private set; }

        internal void Request()
        {
            if (Widget.RequiresViewportPreparation)
            {
                _viewportRequested = true;
            }
            else
            {
                InvalidateContent();
            }
        }

        internal override bool PrepareViewportContent()
        {
            if (!_viewportRequested)
            {
                return false;
            }

            _viewportRequested = false;
            PreparationSurface!.RefreshElementContent(this);
            return true;
        }

        protected override UiElementContent? BuildContent(Widget next, UiElementBuildContext context)
        {
            UiContextKey<string> key = ((Host)next).ContextKey;
            string value = UiUseEnvironment.Read(context.Environment, key);
            return new(HookTestUi.Reader(key), ownsContent: true, onCommitted: () => AcceptedValue = value);
        }

        protected override Action? PrepareUpdate(Host next, UiElementUpdateContext context)
        {
            PreparedSurface = context.Surface;
            return null;
        }

        protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
        {
            Vector2 size = constraints.Constrain(new(100));
            foreach (UiElement child in Children)
            {
                LayoutChild(child, UiBoxConstraints.Tight(size));
                SetChildOffset(child, Vector2.Zero);
            }

            return size;
        }
    }

    private sealed class Dispatcher : IUiDispatcher
    {
        public bool CheckAccess() => true;

        public ValueTask InvokeAsync(Action action, CancellationToken cancellationToken = default)
        {
            action();
            return ValueTask.CompletedTask;
        }

        public ValueTask<T> InvokeAsync<T>(Func<T> action, CancellationToken cancellationToken = default) => ValueTask.FromResult(action());
    }
}
