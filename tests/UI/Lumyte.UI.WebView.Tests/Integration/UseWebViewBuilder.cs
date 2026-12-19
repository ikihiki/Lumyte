using System.Reflection;
using Lumyte.UI.Application;
using Lumyte.UI.Application.Headless;
using Lumyte.UI.Application.WebView.Cef;

namespace Lumyte.UI.WebView.Tests;

/// <summary>Checks the real CEF application connector without starting its helper until requested.</summary>
public sealed partial class UseWebViewTests
{
    private static UiApplicationBuilder Builder()
    {
        UiApplicationBuilder builder = UiApplication.CreateBuilder().UseHeadless().Configure(new() { FrameInterval = TimeSpan.FromMilliseconds(1) });

        // Engine-free real-window fixture; product still rejects a non-desktop driver.
        typeof(UiApplicationBuilder).GetProperty("IntegrationDriverKind", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(builder, "desktop");
        return builder.UseCefWebViews(new());
    }
}
