using Xunit;
using static Lumyte.UI.CoreCompose;

namespace Lumyte.UI.Tests;

/// <summary>Verifies viewport geometry, nested residuals and controller lifetime.</summary>
public sealed partial class C5ScrollTests
{
    /// <summary>Checks synchronous reentry, disposal and foreign-thread rejection.</summary>
    [Trait("Execution", "Integration")]
    [Fact]
    public void ControllerReentryDisposalAndOwnerThread()
    {
        using var controller = new ScrollController();
        using var surface = new UiSurface(ScrollView(controller: controller)[SizedBox(height: 300)]);
        surface.SetViewport(new(100));
        surface.UpdateLayout();
        int calls = 0;
        controller.OnChanged = value =>
        {
            calls++;
            if (value == 20)
            {
                controller.ScrollTo(40);
            }
        };
        controller.ScrollTo(20);
        Assert.Equal(2, calls);
        Assert.Equal(40, controller.Offset);
        Exception? foreignThreadError = null;
        var thread = new Thread(() => foreignThreadError = Record.Exception(() => controller.ScrollTo(50)));
        thread.Start();
        thread.Join();
        Assert.IsType<InvalidOperationException>(foreignThreadError);
        controller.OnChanged = _ => controller.Dispose();
        controller.ScrollTo(60);
        surface.UpdateLayout();
        Assert.False(controller.IsAttached);
        Assert.Throws<ObjectDisposedException>(() => controller.ScrollTo(0));
    }
}
