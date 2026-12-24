using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Represents planner tests for the build engine.</summary>
public sealed class PlannerTests
{
    private static string Dotnet => Environment.GetEnvironmentVariable("DOTNET_HOST_PATH")
        ?? (Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } root ? Path.Combine(root, "dotnet") : "dotnet");
    /// <summary>Verifies undeclared changes invalidate conservative managed artifact keys.</summary>
    [Fact]
    public async Task UnknownNativeChangesInvalidateManagedKeysAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        string project = Path.Combine(fixture.Root, "a.csproj");
        File.WriteAllText(project, File.ReadAllText(project).Replace("</PropertyGroup>", "<EnableDefaultNoneItems>false</EnableDefaultNoneItems></PropertyGroup>", StringComparison.Ordinal));
        string source = Path.Combine(fixture.Root, "undeclared.cpp");
        File.WriteAllText(source, "int answer(){return 1;}");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "init", "-q"); await CommitAsync("baseline");
        File.WriteAllText(source, "int answer(){return 2;}"); await CommitAsync("first native edit");
        var planner = new BuildPlanner(fixture.Root, Dotnet);
        BuildPlan first = await PlanAsync();
        File.WriteAllText(source, "int answer(){return 3;}"); await CommitAsync("second native edit");
        BuildPlan second = await PlanAsync();
        Assert.True(Assert.Single(first.Actions).Affected); Assert.True(Assert.Single(second.Actions).Affected);
        Assert.NotEqual(first.Actions[0].InputKey, second.Actions[0].InputKey);
        File.Delete(source); await CommitAsync("delete native input");
        BuildPlan deleted = await PlanAsync();
        Assert.NotEqual(second.Actions[0].InputKey, Assert.Single(deleted.Actions).InputKey);
        Task<BuildPlan> PlanAsync() => planner.CreateAsync(new("HEAD~1", "HEAD", false, MissingArtifactPolicy.BuildMissing), default);
        async Task CommitAsync(string message)
        {
            await BuildPlanner.RunAsync("git", fixture.Root, default, "add", ".");
            await BuildPlanner.RunAsync("git", fixture.Root, default, "-c", "user.name=Fixture", "-c", "user.email=fixture@example.invalid", "commit", "-qm", message);
        }
    }
    /// <summary>Verifies selected opaque toolchains fail before artifact reuse while boundaries remain inspectable.</summary>
    [Theory]
    [InlineData("asset", "Opaque native asset")]
    [InlineData("import", "Legacy native import")]
    [InlineData("shader", "SlangShader")]
    public async Task SelectedLegacyToolchainsFailClosedAsync(string kind, string diagnostic)
    {
        using var fixture = new ModuleTests.ModuleFixture();
        string project = Path.Combine(fixture.Root, "a.csproj");
        string declaration;
        if (kind == "import")
        {
            Directory.CreateDirectory(Path.Combine(fixture.Root, "build/Targets"));
            File.WriteAllText(Path.Combine(fixture.Root, "build/Targets/ParleyNative.targets"), "<Project/>");
            declaration = "<Import Project='build/Targets/ParleyNative.targets'/>";
        }
        else if (kind == "asset")
        {
            declaration = "<ItemGroup><Content Include='artifacts/native/legacy.so'/></ItemGroup>";
        }
        else
        {
            File.WriteAllText(Path.Combine(fixture.Root, "shader.slang"), "// source-defined shader");
            declaration = "<ItemGroup><SlangShader Include='shader.slang'/></ItemGroup>";
        }
        File.WriteAllText(project, File.ReadAllText(project).Replace("</Project>", declaration + "</Project>", StringComparison.Ordinal));
        await BuildPlanner.RunAsync("git", fixture.Root, default, "init", "-q");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "add", ".");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "-c", "user.name=Fixture", "-c", "user.email=fixture@example.invalid", "commit", "-qm", "baseline");
        File.WriteAllText(Path.Combine(fixture.Root, "Changed.cs"), "public class Changed {}");
        var planner = new BuildPlanner(fixture.Root, Dotnet);
        await planner.CheckBoundariesAsync();
        NotSupportedException error = await Assert.ThrowsAsync<NotSupportedException>(() => planner.CreateAsync(new("HEAD", "HEAD", true, MissingArtifactPolicy.RequirePrebuilt), default));
        Assert.Contains(diagnostic, error.Message); Assert.Contains("a.csproj", error.Message);
    }
    /// <summary>Performs output collisions require verified evaluated property equivalence asynchronously, observing cancellation.</summary>
    /// <param name="requested">The requested used by this operation.</param>
    /// <param name="equivalent">The equivalent used by this operation.</param>
    [Theory]
    [InlineData("Native", true)]
    [InlineData("Browser", false)]
    public async Task OutputCollisionsRequireVerifiedEvaluatedPropertyEquivalenceAsync(string requested, bool equivalent)
    {
        using var fixture = new ModuleTests.ModuleFixture();
        string product = Path.Combine(fixture.Root, "a.csproj");
        File.WriteAllText(product, File.ReadAllText(product).Replace("</PropertyGroup>", "<Flavor Condition='&apos;$(Flavor)&apos; == &apos;&apos;'>Native</Flavor><BaseOutputPath>bin/product/</BaseOutputPath><IntermediateOutputPath>obj/product/$(Configuration)/</IntermediateOutputPath></PropertyGroup>"));
        Directory.CreateDirectory(Path.Combine(fixture.Root, "consumer"));
        File.WriteAllText(Path.Combine(fixture.Root, "consumer/consumer.csproj"), "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup><ItemGroup><ProjectReference Include='../a.csproj' AdditionalProperties='Flavor=" + requested + "'/></ItemGroup></Project>");
        string slnx = Path.Combine(fixture.Root, "A.slnx"); File.WriteAllText(slnx, File.ReadAllText(slnx).Replace("</Solution>", "<Project Path='consumer/consumer.csproj'/></Solution>"));
        await BuildPlanner.RunAsync("git", fixture.Root, default, "init", "-q"); await BuildPlanner.RunAsync("git", fixture.Root, default, "add", ".");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "-c", "user.name=Test", "-c", "user.email=test@example.invalid", "commit", "-qm", "baseline");
        File.WriteAllText(Path.Combine(fixture.Root, "Changed.cs"), "public class Changed {}");
        var planner = new BuildPlanner(fixture.Root, Dotnet);
        if (!equivalent) { InvalidDataException error = await Assert.ThrowsAsync<InvalidDataException>(() => planner.CreateAsync(new("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing), default)); Assert.Contains("Conflicting variant output", error.Message); return; }
        BuildPlan plan = await planner.CreateAsync(new("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing), default);
        PlannedAction dependency = Assert.Single(plan.Actions.Where(a => a.ProjectPath == "a.csproj"));
        Assert.Contains(dependency.Id, Assert.Single(plan.Actions.Where(a => a.ProjectPath == "consumer/consumer.csproj")).PrerequisiteIds);
    }
    /// <summary>Verifies build module plans isolated outputs and propagates properties.</summary>
    [Fact]
    public async Task BuildModulePlansIsolatedOutputsAndPropagatesPropertiesAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        string slnx = Path.Combine(fixture.Root, "A.slnx");
        File.WriteAllText(slnx, File.ReadAllText(slnx).Replace("Value='a'", "Value='build'").Replace("</Solution>", "<Project Path='runner/runner.csproj'/></Solution>"));
        Directory.CreateDirectory(Path.Combine(fixture.Root, "runner"));
        File.WriteAllText(Path.Combine(fixture.Root, "runner/runner.csproj"), "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup><ItemGroup><ProjectReference Include='../a.csproj'/></ItemGroup></Project>");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "init", "-q"); await BuildPlanner.RunAsync("git", fixture.Root, default, "add", ".");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "-c", "user.name=Test", "-c", "user.email=test@example.invalid", "commit", "-qm", "baseline");
        File.WriteAllText(Path.Combine(fixture.Root, "Changed.cs"), "public class Changed {} ");
        BuildPlan plan = await new BuildPlanner(fixture.Root, Dotnet).CreateAsync(new("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing), default);
        Assert.Equal(2, plan.Actions.Length);
        Assert.All(plan.Actions, action =>
        {
            Assert.Equal("bin/planned/", action.Properties["BaseOutputPath"]);
            Assert.Equal("obj/planned/", action.Properties["BaseIntermediateOutputPath"]);
            Assert.All(action.OutputDirectories, path => Assert.True(path.Contains("/planned/", StringComparison.Ordinal)));
        });
        PlannedAction runner = Assert.Single(plan.Actions.Where(a => a.ProjectPath == "runner/runner.csproj"));
        Assert.Contains(Assert.Single(plan.Actions.Where(a => a.ProjectPath == "a.csproj")).Id, runner.PrerequisiteIds);
    }
    /// <summary>Verifies boundary check collects all stale references.</summary>
    [Fact]
    public async Task BoundaryCheckCollectsAllStaleReferencesAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        string project = Path.Combine(fixture.Root, "a.csproj");
        File.WriteAllText(project, File.ReadAllText(project).Replace("</Project>", "<ItemGroup><ProjectReference Include='missing-one.csproj'/><ProjectReference Include='missing-two.csproj'/></ItemGroup></Project>"));
        string dotnet = Dotnet;
        InvalidDataException error = await Assert.ThrowsAsync<InvalidDataException>(() => new BuildPlanner(fixture.Root, dotnet).CheckBoundariesAsync());
        Assert.Contains("Missing/stale project reference", error.Message); Assert.Contains("missing-one.csproj", error.Message); Assert.Contains("missing-two.csproj", error.Message);
    }
    /// <summary>Performs reference properties select evaluated variant asynchronously, observing cancellation.</summary>
    /// <param name="flavor">The flavor used by this operation.</param>
    /// <param name="remove">The remove used by this operation.</param>
    [Theory]
    [InlineData("Flavor", false)]
    [InlineData("Other", false)]
    [InlineData("Flavor", true)]
    public async Task ReferencePropertiesSelectEvaluatedVariantAsync(string flavor, bool remove)
    {
        using var fixture = new ModuleTests.ModuleFixture();
        File.WriteAllText(Path.Combine(fixture.Root, "a.csproj"), "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework><EnableDefaultCompileItems>false</EnableDefaultCompileItems><EnableDefaultNoneItems>false</EnableDefaultNoneItems><BaseOutputPath>bin/$(Flavor)/</BaseOutputPath><IntermediateOutputPath>obj/$(Flavor)/$(Configuration)/</IntermediateOutputPath></PropertyGroup><ItemGroup><AdditionalFiles Include='$(Flavor).txt' Condition='&apos;$(Flavor)&apos; != &apos;&apos;' /></ItemGroup></Project>");
        File.WriteAllText(Path.Combine(fixture.Root, flavor + ".txt"), "variant input");
        string metadata = remove ? "AdditionalProperties='Flavor=" + flavor + "' GlobalPropertiesToRemove='RuntimeIdentifier;SelfContained;Configuration'" : "AdditionalProperties='Flavor=" + flavor + "'";
        File.WriteAllText(Path.Combine(fixture.Root, "consumer.csproj"), "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework><EnableDefaultCompileItems>false</EnableDefaultCompileItems><EnableDefaultNoneItems>false</EnableDefaultNoneItems><BaseOutputPath>bin/consumer/</BaseOutputPath><IntermediateOutputPath>obj/consumer/</IntermediateOutputPath></PropertyGroup><ItemGroup><ProjectReference Include='a.csproj' " + metadata.Replace("Flavor=" + flavor, "Flavor=Before", StringComparison.Ordinal) + " /></ItemGroup></Project>");
        string slnx = Path.Combine(fixture.Root, "A.slnx"); File.WriteAllText(slnx, File.ReadAllText(slnx).Replace("</Solution>", "<Project Path='consumer.csproj'/></Solution>"));
        string dotnet = Dotnet;
        await BuildPlanner.RunAsync("git", fixture.Root, default, "init", "-q"); await BuildPlanner.RunAsync("git", fixture.Root, default, "add", ".");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "-c", "user.name=Test", "-c", "user.email=test@example.invalid", "commit", "-qm", "initial");
        string consumerPath = Path.Combine(fixture.Root, "consumer.csproj");
        File.WriteAllText(consumerPath, File.ReadAllText(consumerPath).Replace("Flavor=Before", "Flavor=" + flavor, StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(fixture.Root, flavor + ".txt"), "changed variant input");
        BuildPlan plan = await new BuildPlanner(fixture.Root, dotnet).CreateAsync(new("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing), default);
        PlannedAction variant = Assert.Single(plan.Actions.Where(a => a.ProjectPath == "a.csproj" && a.Properties.ContainsKey("Flavor")));
        Assert.Equal(flavor, variant.Properties["Flavor"]);
        if (remove)
        {
            Assert.Equal("Debug", variant.Properties["Configuration"]);
        }

        PlannedAction consumer = Assert.Single(plan.Actions.Where(a => a.ProjectPath == "consumer.csproj")); Assert.Contains(variant.Id, consumer.PrerequisiteIds);
    }
    /// <summary>Verifies fingerprint is ordered and content based.</summary>
    [Fact]
    public void FingerprintIsOrderedAndContentBased()
    {
        Assert.Equal(Fingerprint.Compute([new("a", "1"), new("b", null)]), Fingerprint.Compute([new("b", null), new("a", "1")]));
        Assert.NotEqual(Fingerprint.Compute([new("a", null)]), Fingerprint.Compute([new("a", "")]));
    }
    /// <summary>Verifies test only change keeps product unaffected and schedules verify.</summary>
    [Fact]
    public async Task TestOnlyChangeKeepsProductUnaffectedAndSchedulesVerifyAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        File.WriteAllText(Path.Combine(fixture.Root, "test.csproj"), "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework><IsTestProject>true</IsTestProject><BaseOutputPath>bin/test/</BaseOutputPath><IntermediateOutputPath>obj/test/</IntermediateOutputPath></PropertyGroup><ItemGroup><ProjectReference Include='a.csproj'/></ItemGroup></Project>");
        string product = Path.Combine(fixture.Root, "a.csproj"); File.WriteAllText(product, File.ReadAllText(product).Replace("</PropertyGroup>", "<EnableDefaultNoneItems>false</EnableDefaultNoneItems></PropertyGroup>"));
        string solution = Path.Combine(fixture.Root, "A.slnx"); File.WriteAllText(solution, File.ReadAllText(solution).Replace("</Solution>", "<Project Path='test.csproj'><Properties Name='Lumyte.Project'><Property Name='Role' Value='Test'/></Properties></Project></Solution>"));
        string dotnet = Dotnet;
        await BuildPlanner.RunAsync("git", fixture.Root, default, "init", "-q"); await CommitAsync("initial");
        File.WriteAllText(Path.Combine(fixture.Root, "TestOnly.txt"), "changed");
        // Explicit evaluated input: do not rely on folder ownership heuristics.
        string test = Path.Combine(fixture.Root, "test.csproj"); File.WriteAllText(test, File.ReadAllText(test).Replace("</Project>", "<ItemGroup><AdditionalFiles Include='TestOnly.txt'/></ItemGroup></Project>")); await CommitAsync("test input");
        BuildPlan plan = await new BuildPlanner(fixture.Root, dotnet).CreateAsync(new("HEAD~1", "HEAD", false, MissingArtifactPolicy.RequirePrebuilt), default);
        Assert.False(Assert.Single(plan.Actions.Where(a => a.ProjectPath == "a.csproj")).Affected);
        PlannedAction verify = Assert.Single(plan.Actions.Where(a => a.Kind == ActionKind.Verify)); Assert.Equal("Cpu", verify.Category); Assert.Single(verify.PrerequisiteIds);
        async Task CommitAsync(string message) { await BuildPlanner.RunAsync("git", fixture.Root, default, "add", "."); await BuildPlanner.RunAsync("git", fixture.Root, default, "-c", "user.name=Test", "-c", "user.email=test@example.invalid", "commit", "-qm", message); }
    }
    /// <summary>Verifies real git and msbuild select changed project.</summary>
    [Fact]
    public async Task RealGitAndMsbuildSelectChangedProjectAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        string dotnet = Dotnet;
        await BuildPlanner.RunAsync("git", fixture.Root, default, "init", "-q");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "add", ".");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "-c", "user.name=Test", "-c", "user.email=test@example.invalid", "commit", "-qm", "initial");
        File.WriteAllText(Path.Combine(fixture.Root, "a.cs"), "public class A {}");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "add", ".");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "-c", "user.name=Test", "-c", "user.email=test@example.invalid", "commit", "-qm", "source");
        var planner = new BuildPlanner(fixture.Root, dotnet);
        BuildPlan plan = await planner.CreateAsync(new("HEAD~1", "HEAD", false, MissingArtifactPolicy.RequirePrebuilt), default);
        Assert.True(Assert.Single(plan.Actions).Affected); Assert.Equal(ActionKind.Build, plan.Actions[0].Kind);
        BuildPlan repeated = await planner.CreateAsync(new("HEAD~1", "HEAD", false, MissingArtifactPolicy.RequirePrebuilt), default);
        Assert.Equal(plan.InputFingerprint, repeated.InputFingerprint); Assert.Equal(plan.Actions[0].InputKey, repeated.Actions[0].InputKey);
        Assert.All(plan.Inputs, i => Assert.False(i.Path.StartsWith("../", StringComparison.Ordinal)));
    }
}
