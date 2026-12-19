using Lumyte.UI.Application.Headless;
using Lumyte.UI.Navigation;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Lumyte.UI.Application.Navigation.Tests;

/// <summary>Checks route registration is passive, atomic and frozen with application services.</summary>
public sealed partial class RegistrationTests
{
    /// <summary>Checks existing scoped factories are not run at registration or Build and group names stay canonical.</summary>
    /// <returns>The verification.</returns>
    [Fact]
    public async Task RegistrationIsPassiveAndFreezesGroupsAndServicesAtBuildAsync()
    {
        int calls = 0;
        UiApplicationBuilder builder = UiApplication.CreateBuilder().UseHeadless();
        builder.Services.AddScoped<EmptyPage>(_ =>
        {
            calls++;
            return new();
        });
        UiPageGroupBuilder group = builder.MapGroup("/settings").MapGroup("/advanced");
        UiPageKey<UiNoArgs> first = group.MapPage<EmptyPage>("/");
        Assert.Equal("/settings/advanced", first.Value);
        Assert.Equal("/settings/advanced/other", group.MapPage<EmptyPage>("/other").Value);
        Assert.Single(builder.Services, item => item.ServiceType == typeof(EmptyPage));
        Assert.DoesNotContain(builder.Services, item => item.ServiceType == typeof(IUiPage));
        builder.UseNavigation(first.Value);
        await using UiApplication app = builder.Build();
        Assert.Equal(0, calls);
        Assert.True(builder.Services.IsReadOnly);
        Assert.Throws<InvalidOperationException>(() => group.MapPage<EmptyPage>("/late"));
        Assert.Throws<InvalidOperationException>(() => group.MapGroup("/late"));
        Assert.Throws<InvalidOperationException>(() => builder.MapPage<EmptyPage>("/late"));
    }

    /// <summary>Checks Build validates later service changes and that failure does not freeze a repairable builder.</summary>
    /// <returns>The verification.</returns>
    [Fact]
    public async Task BuildRejectsContextReplacementAndAllowsRepairBeforeSuccessfulFreezeAsync()
    {
        UiApplicationBuilder builder = UiApplication.CreateBuilder().UseHeadless();
        builder.MapPage<EmptyPage>("/");
        builder.UseNavigation("/");
        var replacement = ServiceDescriptor.Scoped<UiPageContext>(_ => null!);
        builder.Services.Add(replacement);
        Assert.Throws<ArgumentException>(() => builder.Build());
        Assert.False(builder.Services.IsReadOnly);
        builder.Services.Remove(replacement);
        await using UiApplication app = builder.Build();
    }

    /// <summary>Checks initial route validation occurs at Build without running a page factory.</summary>
    /// <param name="typed">Whether the route has a mismatched argument type rather than being absent.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InitialPageMustResolveAsNoArguments(bool typed)
    {
        UiApplicationBuilder builder = UiApplication.CreateBuilder().UseHeadless();
        builder.UseNavigation("/initial");
        if (typed)
        {
            builder.MapPage<EmptyPage, int>(new("/initial"), static value => value);
        }

        Assert.Throws<ArgumentException>(() => builder.Build());
        Assert.Throws<InvalidOperationException>(() => builder.UseNavigation("/initial"));
    }
}
