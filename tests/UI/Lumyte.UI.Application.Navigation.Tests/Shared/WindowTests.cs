using Xunit;
using static Lumyte.UI.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

namespace Lumyte.UI.Application.Navigation.Tests;

/// <summary>Checks DI page factories create independent navigation controllers for each window instance.</summary>
public sealed partial class WindowTests
{
    private sealed class WindowProbe
    {
        internal List<UiPageContext> Contexts { get; } = [];

        internal int Disposals { get; set; }
    }

    private sealed class MutableArguments
    {
        internal int Value { get; set; }
    }

    private sealed class DocumentPage(UiPageContext context, WindowProbe probe) : IUiPage, IAsyncDisposable
    {
        public Widget Build(UiPageContext current)
        {
            Assert.Same(context, current);
            probe.Contexts.Add(current);
            return Panel();
        }

        public ValueTask DisposeAsync()
        {
            probe.Disposals++;
            return ValueTask.CompletedTask;
        }
    }
}
