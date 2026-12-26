using System.Collections.Immutable;
using Lumyte.Build.Hosting;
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
        var planner = new BuildPlanner(fixture.Root, Dotnet, new GitBuildSource(fixture.Root));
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
    [InlineData("dll", "Opaque native asset")]
    [InlineData("isolated-dll", "Opaque native asset")]
    [InlineData("import", "Declared native requirement")]
    [InlineData("shader", "SlangShader")]
    public async Task SelectedLegacyToolchainsFailClosedAsync(string kind, string diagnostic)
    {
        using var fixture = new ModuleTests.ModuleFixture();
        string project = Path.Combine(fixture.Root, "a.csproj");
        string declaration;
        if (kind == "import")
        {
            Directory.CreateDirectory(Path.Combine(fixture.Root, "build/Targets"));
            File.WriteAllText(Path.Combine(fixture.Root, "build/Targets/UnregisteredProducer.targets"), "<Project><ItemGroup><LumyteNativeRequirement Include='unregistered-producer'/></ItemGroup></Project>");
            declaration = "<Import Project='build/Targets/UnregisteredProducer.targets'/>";
        }
        else if (kind == "isolated-dll")
        {
            declaration = "<ItemGroup><Content Include='$(OutputPath)native.dll'/></ItemGroup>";
        }
        else if (kind is "asset" or "dll")
        {
            declaration = "<ItemGroup><Content Include='artifacts/native/legacy." + (kind == "dll" ? "dll" : "so") + "'/></ItemGroup>";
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
        var planner = new BuildPlanner(fixture.Root, Dotnet, new GitBuildSource(fixture.Root));
        await planner.CheckBoundariesAsync();
        NotSupportedException error = await Assert.ThrowsAsync<NotSupportedException>(() => planner.CreateAsync(new("HEAD", "HEAD", true, MissingArtifactPolicy.RequirePrebuilt) { IsolateVariantOutputs = kind == "isolated-dll" }, default));
        Assert.Contains(diagnostic, error.Message); Assert.Contains("a.csproj", error.Message);
    }
    /// <summary>Verifies packaged managed self-outputs are not classified as opaque native assets.</summary>
    [Theory]
    [InlineData("$(TargetPath)")]
    [InlineData("$(OutputPath)$(AssemblyName).dll")]
    public async Task IsolatedManagedSelfOutputIsNotOpaqueAsync(string output)
    {
        using var fixture = new ModuleTests.ModuleFixture();
        string project = Path.Combine(fixture.Root, "a.csproj");
        File.WriteAllText(project, File.ReadAllText(project).Replace("</Project>", "<ItemGroup><None Include='" + output + "' Pack='true'/></ItemGroup></Project>", StringComparison.Ordinal));
        await BuildPlanner.RunAsync("git", fixture.Root, default, "init", "-q");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "add", ".");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "-c", "user.name=Fixture", "-c", "user.email=fixture@example.invalid", "commit", "-qm", "baseline");
        File.WriteAllText(Path.Combine(fixture.Root, "Changed.cs"), "public class Changed {}");
        BuildPlan plan = await new BuildPlanner(fixture.Root, Dotnet, new GitBuildSource(fixture.Root)).CreateAsync(new("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing) { IsolateVariantOutputs = true }, default);
        Assert.NotEmpty(plan.Actions);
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
        var planner = new BuildPlanner(fixture.Root, Dotnet, new GitBuildSource(fixture.Root));
        if (!equivalent) { InvalidDataException error = await Assert.ThrowsAsync<InvalidDataException>(() => planner.CreateAsync(new("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing), default)); Assert.Contains("Conflicting variant output", error.Message); return; }
        BuildPlan plan = await planner.CreateAsync(new("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing), default);
        PlannedAction dependency = Assert.Single(plan.Actions.Where(a => a.ProjectPath == "a.csproj"));
        Assert.Contains(dependency.Id, Assert.Single(plan.Actions.Where(a => a.ProjectPath == "consumer/consumer.csproj")).PrerequisiteIds);
    }
    /// <summary>Verifies opt-in isolation separates real reference variants and remains portable across snapshots.</summary>
    [Fact]
    public async Task IsolatedReferenceVariantsArePortableAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        File.WriteAllText(Path.Combine(fixture.Root, "a.csproj"), "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework><EnableDefaultCompileItems>false</EnableDefaultCompileItems><EnableDefaultNoneItems>false</EnableDefaultNoneItems><Flavor Condition='&apos;$(Flavor)&apos; == &apos;&apos;'>Default</Flavor><DefineConstants Condition='&apos;$(Flavor)&apos; == &apos;Custom&apos;'>CUSTOM</DefineConstants></PropertyGroup><ItemGroup><Compile Include='Library.cs'/></ItemGroup></Project>");
        File.WriteAllText(Path.Combine(fixture.Root, "Library.cs"), "#if CUSTOM\npublic class Library { public static int Custom() => 42; }\n#else\npublic class Library { public static int Default() => 1; }\n#endif");
        Directory.CreateDirectory(Path.Combine(fixture.Root, "consumer"));
        File.WriteAllText(Path.Combine(fixture.Root, "consumer/consumer.csproj"), "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType></PropertyGroup><ItemGroup><ProjectReference Include='../a.csproj' AdditionalProperties='Flavor=Custom'/></ItemGroup></Project>");
        string solution = Path.Combine(fixture.Root, "A.slnx");
        File.WriteAllText(solution, File.ReadAllText(solution).Replace("</Solution>", "<Project Path='consumer/consumer.csproj'/></Solution>", StringComparison.Ordinal));
        await BuildPlanner.RunAsync("git", fixture.Root, default, "init", "-q");
        await CommitAsync();
        File.WriteAllText(Path.Combine(fixture.Root, "consumer/Changed.cs"), "public class Changed { public static void Main() => System.Console.WriteLine(Library.Custom()); }");
        await CommitAsync();
        var planner = new BuildPlanner(fixture.Root, Dotnet, new GitBuildSource(fixture.Root));
        var request = new PlanningRequest("HEAD~1", "HEAD", false, MissingArtifactPolicy.BuildMissing) { IsolateVariantOutputs = true };
        BuildPlan snapshot = await planner.CreateAsync(request, default);
        BuildPlan repeat = await planner.CreateAsync(request, default);
        BuildPlan working = await planner.CreateAsync(request with { IncludeWorkingTree = true }, default);
        Assert.Equal(snapshot.Actions.Select(a => (a.Id, a.InputKey)), repeat.Actions.Select(a => (a.Id, a.InputKey)));
        Assert.Equal(snapshot.Actions.Select(a => (a.Id, a.InputKey)), working.Actions.Select(a => (a.Id, a.InputKey)));
        Assert.All(snapshot.Actions, action =>
        {
            Assert.False(Path.IsPathRooted(action.Properties["BaseOutputPath"]));
            Assert.All(action.OutputDirectories, output => Assert.StartsWith("artifacts/build/variants/", output));
        });
        PlannedAction consumer = Assert.Single(snapshot.Actions.Where(a => a.ProjectPath == "consumer/consumer.csproj"));
        PlannedAction custom = Assert.Single(snapshot.Actions.Where(a => a.ProjectPath == "a.csproj" && a.Properties.GetValueOrDefault("Flavor") == "Custom"));
        Assert.Contains(custom.Id, consumer.PrerequisiteIds);
        Assert.NotEqual(custom.OutputDirectories[0], consumer.OutputDirectories[0]);
        // An unknown input selects both the default and custom variants.
        File.WriteAllText(Path.Combine(fixture.Root, "unknown.txt"), "change");
        BuildPlan all = await planner.CreateAsync(request with { IncludeWorkingTree = true }, default);
        PlannedAction[] variants = all.Actions.Where(a => a.ProjectPath == "a.csproj").ToArray();
        Assert.Equal(2, variants.Length);
        Assert.Equal(2, variants.Select(a => a.OutputDirectories[0]).Distinct().Count());
        await new Lumyte.Build.Execution.PlanExecutor(fixture.Root, dotnetPath: Dotnet, source: new GitBuildSource(fixture.Root)).ExecuteAsync(all, all.Actions.Select(a => a.Id).ToImmutableArray(), default);
        Assert.All(variants, variant => Assert.True(File.Exists(Path.Combine(fixture.Root, variant.OutputDirectories[0], "a.dll"))));
        string output = await BuildPlanner.RunAsync(Dotnet, fixture.Root, default, Path.Combine(fixture.Root, consumer.OutputDirectories[0], "consumer.dll"));
        Assert.Equal("42", output.Trim());
        async Task CommitAsync()
        {
            await BuildPlanner.RunAsync("git", fixture.Root, default, "add", ".");
            await BuildPlanner.RunAsync("git", fixture.Root, default, "-c", "user.name=Fixture", "-c", "user.email=fixture@example.invalid", "commit", "-qm", "fixture");
        }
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
        BuildPlan plan = await new BuildPlanner(fixture.Root, Dotnet, new GitBuildSource(fixture.Root)).CreateAsync(new("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing), default);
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
        InvalidDataException error = await Assert.ThrowsAsync<InvalidDataException>(() => new BuildPlanner(fixture.Root, dotnet, new GitBuildSource(fixture.Root)).CheckBoundariesAsync());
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
        BuildPlan plan = await new BuildPlanner(fixture.Root, dotnet, new GitBuildSource(fixture.Root)).CreateAsync(new("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing), default);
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
        BuildPlan plan = await new BuildPlanner(fixture.Root, dotnet, new GitBuildSource(fixture.Root)).CreateAsync(new("HEAD~1", "HEAD", false, MissingArtifactPolicy.RequirePrebuilt), default);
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
        var planner = new BuildPlanner(fixture.Root, dotnet, new GitBuildSource(fixture.Root));
        BuildPlan plan = await planner.CreateAsync(new("HEAD~1", "HEAD", false, MissingArtifactPolicy.RequirePrebuilt), default);
        Assert.True(Assert.Single(plan.Actions).Affected); Assert.Equal(ActionKind.Build, plan.Actions[0].Kind);
        BuildPlan repeated = await planner.CreateAsync(new("HEAD~1", "HEAD", false, MissingArtifactPolicy.RequirePrebuilt), default);
        Assert.Equal(plan.InputFingerprint, repeated.InputFingerprint); Assert.Equal(plan.Actions[0].InputKey, repeated.Actions[0].InputKey);
        Assert.All(plan.Inputs, i => Assert.False(i.Path.StartsWith("../", StringComparison.Ordinal)));
    }
}
