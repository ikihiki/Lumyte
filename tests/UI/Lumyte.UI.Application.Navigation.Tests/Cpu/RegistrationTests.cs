using Lumyte.UI.Navigation;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static Lumyte.UI.CoreCompose;

namespace Lumyte.UI.Application.Navigation.Tests;

/// <summary>Checks route registration is passive, atomic and frozen with application services.</summary>
public sealed partial class RegistrationTests
{
    /// <summary>Checks duplicate routes do not add page services and invalid routes do not initialize registration infrastructure.</summary>
    [Fact]
    public void InvalidAndDuplicateEntriesLeaveExistingRegistrationsUnchanged()
    {
        UiApplicationBuilder builder = UiApplication.CreateBuilder();
        Assert.Throws<ArgumentException>(() => builder.MapPage<EmptyPage>("bad"));
        Assert.Empty(builder.Services);
        builder.MapPage("/", _ => Panel());
        int count = builder.Services.Count;
        Assert.Throws<ArgumentException>(() => builder.MapPage<EmptyPage>("/"));
        Assert.Equal(count, builder.Services.Count);
        Assert.Throws<ArgumentNullException>(() => builder.MapPage<EmptyPage, int>(new UiPageKey<int>("/typed"), null!));
        Assert.Equal(count, builder.Services.Count);
        Assert.Throws<ArgumentException>(() => builder.MapGroup("/Upper"));
        Assert.Throws<ArgumentException>(() => builder.MapGroup("/group").MapPage("/../bad", _ => Panel()));
        Assert.Equal(count, builder.Services.Count);
    }

    /// <summary>Checks singleton, transient and duplicate service registrations cannot own page scopes.</summary>
    /// <param name="kind">The invalid service registration.</param>
    [Theory]
    [InlineData("singleton")]
    [InlineData("transient")]
    [InlineData("instance")]
    [InlineData("duplicate")]
    public void PageServiceMustBeOneUnkeyedScopedRegistration(string kind)
    {
        UiApplicationBuilder builder = UiApplication.CreateBuilder();
        switch (kind)
        {
            case "singleton":
                builder.Services.AddSingleton<EmptyPage>();
                break;
            case "transient":
                builder.Services.AddTransient<EmptyPage>();
                break;
            case "instance":
                builder.Services.AddSingleton(new EmptyPage());
                break;
            default:
                builder.Services.AddScoped<EmptyPage>();
                builder.Services.AddScoped<EmptyPage>();
                break;
        }

        int count = builder.Services.Count;
        Assert.Throws<ArgumentException>(() => builder.MapPage<EmptyPage>("/"));
        Assert.Equal(count, builder.Services.Count);
    }

    /// <summary>Checks navigation shares the standard content slot and rejects invalid budgets.</summary>
    [Fact]
    public void ContentSourcesAndHistoryBudgetsAreValidated()
    {
        UiApplicationBuilder builder = UiApplication.CreateBuilder().UseRoot(_ => Panel());
        Assert.Throws<ArgumentException>(() => builder.UseNavigation("/"));
        Assert.Throws<ArgumentOutOfRangeException>(() => UiPageWindows.Page(new UiPageKey<UiNoArgs>("/"), new UiNavigationOptions { MaxHistoryEntries = 0 }));
        Assert.Equal("/child", UiApplication.CreateBuilder().MapGroup("/").MapGroup("/child").Prefix);
    }
}
