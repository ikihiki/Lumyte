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
        Directory.CreateDirectory(Path.Combine(fixture.Root, "TestResults"));
        File.WriteAllText(Path.Combine(fixture.Root, "TestResults/ignored.csproj"), "<Project/>");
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
    /// <summary>Preserves module public boundaries while allowing test and sample subjects to be internal.</summary>
    [Theory]
    [InlineData("Library", "Library", "Internal", false)]
    [InlineData("Library", "Contract", "Public", true)]
    [InlineData("Library", "Facade", "Public", true)]
    [InlineData("Library", "Tool", "Public", false)]
    [InlineData("Test", "Library", "Internal", true)]
    [InlineData("Sample", "Library", "Internal", true)]
    [InlineData("Benchmark", "Library", "Internal", false)]
    public void CrossModuleRoleRules(string sourceRole, string targetRole, string visibility, bool allowed)
    {
        using var fixture = new ModuleFixture();
        string definition = Path.Combine(fixture.Root, "A.slnx");
        File.WriteAllText(definition, File.ReadAllText(definition).Replace("<Project Path='a.csproj'/>", $"<Project Path='a.csproj'><Properties Name='Lumyte.Project'><Property Name='Role' Value='{sourceRole}'/></Properties></Project>", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(fixture.Root, "b.csproj"), "<Project/>");
        File.WriteAllText(Path.Combine(fixture.Root, "B.slnx"), $"<Solution><Properties Name='Lumyte.Module'><Property Name='SchemaVersion' Value='1'/><Property Name='Id' Value='b'/></Properties><Project Path='b.csproj'><Properties Name='Lumyte.Project'><Property Name='Role' Value='{targetRole}'/><Property Name='Visibility' Value='{visibility}'/></Properties></Project></Solution>");
        var catalog = ModuleCatalog.Load(fixture.Root);
        IReadOnlyList<string> violations = BoundaryValidator.GetViolations(catalog, new Dictionary<string, IReadOnlyCollection<string>>
        {
            [Path.Combine(fixture.Root, "a.csproj")] = [Path.Combine(fixture.Root, "b.csproj")],
        });
        Assert.Equal(allowed, violations.Count == 0);
    }
    /// <summary>Uses imported, conditional evaluated references without Git or product compilation.</summary>
    [Fact]
    public async Task BoundaryGraphIncludesImportedConditionalReferencesAsync()
    {
        using var fixture = new ModuleFixture();
        string project = Path.Combine(fixture.Root, "a.csproj");
        File.WriteAllText(project, "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework><IsTestProject>true</IsTestProject><LumyteTestCategory>Cpu</LumyteTestCategory></PropertyGroup><Import Project='refs.props'/></Project>");
        File.WriteAllText(Path.Combine(fixture.Root, "b.csproj"), "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>");
        string solution = Path.Combine(fixture.Root, "A.slnx");
        File.WriteAllText(solution, File.ReadAllText(solution).Replace("</Solution>", "<Project Path='b.csproj'/></Solution>", StringComparison.Ordinal));
        string imports = Path.Combine(fixture.Root, "refs.props");
        File.WriteAllText(imports, "<Project/>");
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? (Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } sdk ? Path.Combine(sdk, "dotnet") : "dotnet");
        var planner = new Lumyte.Build.Planning.BuildPlanner(fixture.Root, dotnet);
        IReadOnlyList<Lumyte.Build.Planning.BoundaryProject> before = await planner.ReadBoundaryGraphAsync();
        Assert.Empty(Assert.Single(before, p => p.Project == "a.csproj").Dependencies);
        File.WriteAllText(imports, """<Project><ItemGroup Condition="'$(Configuration)' == 'Release'"><ProjectReference Include="b.csproj"/></ItemGroup></Project>""");
        IReadOnlyList<Lumyte.Build.Planning.BoundaryProject> after = await planner.ReadBoundaryGraphAsync();
        Lumyte.Build.Planning.BoundaryProject subject = Assert.Single(after, p => p.Project == "a.csproj");
        Assert.True(subject.IsTest); Assert.Equal("Cpu", subject.Category);
        Assert.Equal(Assert.Single(after, p => p.Project == "b.csproj").Id, Assert.Single(subject.Dependencies));
        Assert.False(Directory.Exists(Path.Combine(fixture.Root, "bin")));
    }
    internal sealed class ModuleFixture : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "lumyte-test-" + Guid.NewGuid().ToString("N"));
        public ModuleFixture() { Directory.CreateDirectory(Root); File.WriteAllText(Path.Combine(Root, "a.csproj"), "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>"); File.WriteAllText(Path.Combine(Root, "A.slnx"), "<Solution><Properties Name='Lumyte.Module'><Property Name='SchemaVersion' Value='1'/><Property Name='Id' Value='a'/></Properties><Project Path='a.csproj'/></Solution>"); }
        public void Dispose() => Directory.Delete(Root, true);
    }
}
