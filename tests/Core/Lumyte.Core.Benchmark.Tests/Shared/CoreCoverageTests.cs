using System.Reflection;

namespace Lumyte.Core.Benchmark.Tests;

/// <summary>Checks the measured Core inventory without a redundant evaluation-scope category.</summary>
public sealed partial class CoreCoverageTests
{
    internal static readonly Assembly[] Assemblies =
    [
        typeof(Lumyte.Core.Benchmark.BenchmarkChecks).Assembly,
        typeof(Lumyte.Mathematics.Benchmark.BenchmarkChecks).Assembly,
        typeof(Lumyte.Memory.Benchmark.BenchmarkChecks).Assembly,
        typeof(Lumyte.TextEditing.Benchmark.BenchmarkChecks).Assembly,
        typeof(Lumyte.Signals.Benchmark.BenchmarkChecks).Assembly,
        typeof(Lumyte.Resources.Benchmark.BenchmarkChecks).Assembly,
        typeof(Lumyte.Settings.Benchmark.BenchmarkChecks).Assembly,
        typeof(Lumyte.Execution.Benchmark.BenchmarkChecks).Assembly,
        typeof(Lumyte.Composition.Benchmark.BenchmarkChecks).Assembly,
        typeof(Lumyte.Execution.Generators.Benchmark.BenchmarkChecks).Assembly,
        typeof(Lumyte.Composition.Generators.Benchmark.BenchmarkChecks).Assembly,
        typeof(Lumyte.StateMachines.Benchmark.BenchmarkChecks).Assembly,
        typeof(Lumyte.Worlds.Benchmark.BenchmarkChecks).Assembly,
    ];
}
