using Lumyte.UI.Application.Headless;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static Lumyte.UI.CoreCompose;

namespace Lumyte.UI.Application.Tests;

/// <summary>Exercises actual headless owner turns and lifecycle boundaries.</summary>
public sealed partial class LifecycleTests
{
    /// <summary>Checks Build freezes registrations without invoking user or driver startup factories.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Fact]
    public async Task BuildIsPassiveAndFreezesConfigurationAsync()
    {
        int calls = 0;
        string[] args = ["original"];
        UiApplicationBuilder builder = UiApplication.CreateBuilder(args);
        builder.UseHeadless().UseRoot(_ =>
        {
            calls++;
            return Panel();
        });
        builder.Services.AddSingleton(_ => new UnresolvedService(() => calls++));
        await using UiApplication app = builder.Build();
        args[0] = "changed";
        Assert.Equal("original", app.Arguments[0]);
        Assert.Equal(0, calls);
        Assert.Equal(UiApplicationState.Created, app.State);
        Assert.False(app.Dispatcher.CheckAccess());
        Assert.Throws<InvalidOperationException>(() => builder.Build());
        Assert.Throws<InvalidOperationException>(() => builder.Services.AddSingleton<object>());
        Assert.Throws<InvalidOperationException>(() => app.Dispatcher.InvokeAsync(() => calls++));
    }

    /// <summary>Checks a failed DI validation leaves the builder retryable without installing a duplicate dispatcher.</summary>
    /// <returns>The verification.</returns>
    [Fact]
    public async Task FailedBuildCanBeCorrectedAndRetriedAsync()
    {
        UiApplicationBuilder builder = Builder().UseRoot(_ => Panel());
        builder.Services.AddSingleton<RequiresDependency>();
        Assert.Throws<AggregateException>(() => builder.Build());
        builder.Services.AddSingleton<Dependency>();
        await using UiApplication app = builder.Build();
        Assert.Equal(UiApplicationState.Created, app.State);
    }
}
