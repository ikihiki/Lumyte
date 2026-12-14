using System.Text.Json.Nodes;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Managed screening selection, strict data validation and bounded execution contracts.</summary>
public sealed partial class ComponentScreeningTests
{
    /// <summary>Selection is conservative and preserves explicit uncovered paths.</summary>
    /// <param name="path">Fixture path.</param>
    /// <param name="count">Fixture count.</param>
    /// <param name="uncovered">Fixture uncovered.</param>
    [Theory]
    [InlineData("README.md", 0, false)]
    [InlineData("docs/design.txt", 0, false)]
    [InlineData("global.json", 12, false)]
    [InlineData("Directory.Build.props", 12, false)]
    [InlineData("src/Directory.Build.targets", 12, false)]
    [InlineData("NuGet.config", 12, false)]
    [InlineData("tools/check.cs", 12, false)]
    [InlineData("build/Build.cs", 12, false)]
    [InlineData(".github/workflows/ci.yml", 12, false)]
    [InlineData("src/Core/Lumyte.Signals/Signal.cs", 12, false)]
    [InlineData("benchmarks/Lumyte.Signals.Benchmarks/Scalar.cs", 12, false)]
    [InlineData("benchmarks/Core/Lumyte.Signals.Benchmark/Scalar.cs", 12, false)]
    [InlineData("benchmarks/Core/Shared/BenchmarkEntry.cs", 12, false)]
    [InlineData("src/Graphics/Renderer.cs", 1, true)]
    [InlineData("benchmarks/Core/Lumyte.Mathematics.Benchmark/Program.cs", 1, true)]
    public void Selection(string path, int count, bool uncovered)
    {
        (ScreeningCase[] Cases, string[] Uncovered, string[] Omissions) selection = ComponentScreening.Select([path]);
        Assert.Equal(count, selection.Cases.Length);
        Assert.Equal(uncovered, selection.Uncovered.Contains(path));
    }

    /// <summary>Manual A/A and mixed changes retain capped unique catalog and omissions.</summary>
    [Fact]
    public void AllAndMixedSelection()
    {
        Assert.Empty(ComponentScreening.Select([]).Cases);
        Assert.Equal(12, ComponentScreening.Select([], true).Cases.Length);
        (ScreeningCase[] Cases, string[] Uncovered, string[] Omissions) mixed = ComponentScreening.Select(["src/Core/Lumyte.Signals/Signal.cs", "native/foo.cpp"]);
        Assert.Equal(12, mixed.Cases.DistinctBy(c => c.Id).Count());
        Assert.Equal(["native/foo.cpp"], mixed.Uncovered);
        Assert.Contains(mixed.Omissions, text => text.Contains("Graphics", StringComparison.Ordinal));
    }

    /// <summary>Zero allocation is valid, and both percentage and absolute thresholds are required.</summary>
    /// <param name="median">Fixture median.</param>
    /// <param name="floor">Fixture floor.</param>
    /// <param name="candidate">Fixture candidate.</param>
    [Theory]
    [InlineData(11, 1, true)]
    [InlineData(10.9, 0.1, false)]
    [InlineData(11, 2, false)]
    [InlineData(9, 1, false)]
    public void Threshold(double median, double floor, bool candidate)
    {
        using var temp = new ScreeningTemporaryDirectory();
        JsonObject baseline = ReadFixture(temp.Path, Fixture());
        var head = (JsonObject)baseline.DeepClone();
        head[ComponentScreening.Catalog[0].Id]!["median_ns"] = median;
        JsonNode row = ComponentScreening.Compare(baseline, head, [ComponentScreening.Catalog[0] with { MinDeltaNs = floor }])[0]!;
        Assert.Equal(candidate, row["latency_candidate"]!.GetValue<bool>());
        Assert.Equal(0, baseline[ComponentScreening.Catalog[0].Id]!["allocated_bytes"]!.GetValue<double>());
    }

    /// <summary>Allocation increases are independent, including a zero baseline.</summary>
    [Fact]
    public void AllocationAndRuntimeIdentity()
    {
        using var temp = new ScreeningTemporaryDirectory();
        JsonObject baseline = ReadFixture(temp.Path, Fixture());
        var head = (JsonObject)baseline.DeepClone();
        head[ComponentScreening.Catalog[0].Id]!["allocated_bytes"] = 8.0;
        JsonNode row = ComponentScreening.Compare(baseline, head, [ComponentScreening.Catalog[0]])[0]!;
        Assert.False(row["latency_candidate"]!.GetValue<bool>());
        Assert.True(row["allocation_increase"]!.GetValue<bool>());
        Assert.Null(row["allocation_delta_percent"]);
        head[ComponentScreening.Catalog[0].Id]!["host_identity"]!["RuntimeVersion"] = "other";
        Assert.Equal("incomparable", Assert.Throws<ScreeningFailure>(() => ComponentScreening.Compare(baseline, head, [ComponentScreening.Catalog[0]])).Status);
        Assert.Throws<ScreeningFailure>(() => ComponentScreening.Compare(baseline, [], [ComponentScreening.Catalog[0]]));
    }

    /// <summary>Missing statistics, allocations, identity, job and samples never become a green result.</summary>
    /// <param name="mutation">Fixture mutation.</param>
    [Theory]
    [InlineData("statistics")]
    [InlineData("memory")]
    [InlineData("host")]
    [InlineData("job")]
    [InlineData("parameters")]
    [InlineData("wrong")]
    [InlineData("duplicate")]
    [InlineData("missing")]
    [InlineData("samples")]
    [InlineData("count")]
    [InlineData("version")]
    [InlineData("configuration")]
    [InlineData("measurement")]
    [InlineData("job-prefix")]
    public void InvalidReports(string mutation)
    {
        using var temp = new ScreeningTemporaryDirectory();
        JsonObject fixture = Fixture();
        JsonNode row = fixture["Benchmarks"]![0]!;
        switch (mutation)
        {
            case "statistics": row["Statistics"] = null; break;
            case "memory": row["Memory"] = null; break;
            case "host": fixture["HostEnvironmentInfo"] = null; break;
            case "job": row["DisplayInfo"] = "Default"; break;
            case "parameters": row["Parameters"] = "Depth=1"; break;
            case "wrong": row["FullName"] = "wrong"; break;
            case "duplicate": fixture["Benchmarks"]!.AsArray().Add(row.DeepClone()); break;
            case "missing": fixture["Benchmarks"]!.AsArray().Clear(); break;
            case "samples": row["Measurements"]!.AsArray().RemoveAt(0); break;
            case "count": row["Statistics"]!["N"] = 7; break;
            case "version": fixture["HostEnvironmentInfo"]!["BenchmarkDotNetVersion"] = "other"; break;
            case "configuration": fixture["HostEnvironmentInfo"]!["Configuration"] = "DEBUG"; break;
            case "job-prefix": row["DisplayInfo"] = row["DisplayInfo"]!.ToString().Replace("IterationCount=8", "IterationCount=80", StringComparison.Ordinal); break;
            case "measurement": row["Measurements"]![0]!["Operations"] = 0; break;
        }

        Assert.Throws<ScreeningFailure>(() => ReadFixture(temp.Path, fixture));
    }

    /// <summary>Boolean, missing, string and non-finite values fail numeric validation.</summary>
    /// <param name="value">Fixture value.</param>
    [Theory]
    [InlineData("null")]
    [InlineData("true")]
    [InlineData("-1")]
    [InlineData("0")]
    [InlineData("\"10\"")]
    [InlineData("1e999")]
    public void InvalidNumbers(string value) => Assert.Throws<ScreeningFailure>(() => ComponentScreening.Finite(JsonNode.Parse(value), "median", true));

    /// <summary>Nonfinite managed values fail allocations too.</summary>
    [Fact]
    public void NonfiniteAndMissingFiles()
    {
        Assert.Throws<ScreeningFailure>(() => ComponentScreening.Finite(JsonValue.Create(double.NaN), "allocation"));
        Assert.Throws<ScreeningFailure>(() => ComponentScreening.Finite(JsonValue.Create(double.PositiveInfinity), "allocation"));
        using var temp = new ScreeningTemporaryDirectory();
        Assert.Equal("missing_data", Assert.Throws<ScreeningFailure>(() => ComponentScreening.ReadBdn(temp.Path, [ComponentScreening.Catalog[0]])).Status);
    }

    /// <summary>Cleanup removes owned read-only Git objects on Windows without ignoring errors.</summary>
    [Fact]
    public void TemporaryDirectoryDeletesReadOnlyGitObject()
    {
        string root;
        using (var temporary = new ScreeningTemporaryDirectory())
        {
            root = temporary.Path;
            string directory = System.IO.Path.Combine(root, "repository", ".git", "objects", "aa");
            Directory.CreateDirectory(directory);
            string file = System.IO.Path.Combine(directory, "readonly-object");
            File.WriteAllText(file, "owned test object");
            File.SetAttributes(file, File.GetAttributes(file) | FileAttributes.ReadOnly);
            Assert.True((File.GetAttributes(file) & FileAttributes.ReadOnly) != 0);
        }

        Assert.False(Directory.Exists(root));
    }
}
