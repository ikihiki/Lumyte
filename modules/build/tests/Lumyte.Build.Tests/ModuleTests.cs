using Lumyte.Build.Modules;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Represents module tests for the build engine.</summary>
public sealed class ModuleTests
{
    /// <summary>Verifies catalog uses registration and excludes fixtures.</summary>
    [Fact]
    public void CatalogUsesRegistrationAndExcludesFixtures()
    {
        using var fixture = new ModuleFixture();
        Directory.CreateDirectory(Path.Combine(fixture.Root, "tests/Fixtures")); File.WriteAllText(Path.Combine(fixture.Root, "tests/Fixtures/ignored.csproj"), "<Project/>");
        var catalog = ModuleCatalog.Load(fixture.Root);
        Assert.Equal("Library", Assert.Single(catalog.Projects.Values).Role);
    }
    /// <summary>Verifies rejects unowned projects.</summary>
    [Fact]
    public void RejectsUnownedProjects()
    {
        using var fixture = new ModuleFixture(); File.WriteAllText(Path.Combine(fixture.Root, "orphan.csproj"), "<Project/>");
        Assert.Throws<InvalidDataException>(() => ModuleCatalog.Load(fixture.Root));
    }
    /// <summary>Verifies rejects internal cross module references.</summary>
    [Fact]
    public void RejectsInternalCrossModuleReferences()
    {
        using var fixture = new ModuleFixture();
        File.WriteAllText(Path.Combine(fixture.Root, "b.csproj"), "<Project/>");
        File.WriteAllText(Path.Combine(fixture.Root, "B.slnx"), "<Solution><Properties Name='Lumyte.Module'><Property Name='SchemaVersion' Value='1'/><Property Name='Id' Value='b'/></Properties><Project Path='b.csproj'/></Solution>");
        var catalog = ModuleCatalog.Load(fixture.Root);
        Assert.Throws<InvalidDataException>(() => BoundaryValidator.Validate(catalog, new Dictionary<string, IReadOnlyCollection<string>> { [Path.Combine(fixture.Root, "a.csproj")] = [Path.Combine(fixture.Root, "b.csproj")] }));
    }
    internal sealed class ModuleFixture : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "lumyte-test-" + Guid.NewGuid().ToString("N"));
        public ModuleFixture() { Directory.CreateDirectory(Root); File.WriteAllText(Path.Combine(Root, "a.csproj"), "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>"); File.WriteAllText(Path.Combine(Root, "A.slnx"), "<Solution><Properties Name='Lumyte.Module'><Property Name='SchemaVersion' Value='1'/><Property Name='Id' Value='a'/></Properties><Project Path='a.csproj'/></Solution>"); }
        public void Dispose() => Directory.Delete(Root, true);
    }
}
