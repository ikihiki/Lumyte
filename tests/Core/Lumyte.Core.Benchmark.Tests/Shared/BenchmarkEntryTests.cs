using BenchmarkDotNet.Attributes;

namespace Lumyte.Core.Benchmark.Tests;

/// <summary>Checks mode policy without running timed benchmarks.</summary>
public sealed partial class BenchmarkEntryTests
{
    /// <summary>Benchmarks without any categories remain catalog-visible but cannot be measured.</summary>
    public class UncategorizedFixture
    {
        /// <summary>Declares no categories or measurement purposes.</summary>
        [Benchmark]
        public void Work() => throw new InvalidOperationException("Unexpected workload execution.");
    }

    /// <summary>Semantic tags alone must not grant measurement eligibility.</summary>
    [BenchmarkCategory("Semantic")]
    public class PurposeFixture
    {
        /// <summary>Declares no measurement purpose.</summary>
        [Benchmark]
        public void Untagged() => throw new InvalidOperationException("Unexpected workload execution.");

        /// <summary>Declares screening only.</summary>
        [Benchmark]
        [BenchmarkCategory("Screening")]
        public void Screen() => throw new InvalidOperationException("Unexpected workload execution.");

        /// <summary>Declares comparison only.</summary>
        [Benchmark]
        [BenchmarkCategory("Comparison")]
        public void Compare() => throw new InvalidOperationException("Unexpected workload execution.");

        /// <summary>Declares diagnosis only.</summary>
        [Benchmark]
        [BenchmarkCategory("Diagnostic")]
        public void Diagnose() => throw new InvalidOperationException("Unexpected workload execution.");

        /// <summary>Combines independent measurement purposes.</summary>
        [Benchmark]
        [BenchmarkCategory("Screening", "Comparison")]
        public void Multiple() => throw new InvalidOperationException("Unexpected workload execution.");

        /// <summary>The compatibility exclusion marker does not itself grant any purpose.</summary>
        [Benchmark]
        [BenchmarkCategory("diagnostic-only")]
        public void LegacyMarker() => throw new InvalidOperationException("Unexpected workload execution.");
    }

    /// <summary>Provides a purpose category inherited by a concrete benchmark class.</summary>
    [BenchmarkCategory("Screening")]
    public abstract class PurposeBase;

    /// <summary>Combines inherited class and local method purposes through BDN descriptors.</summary>
    public class InheritedPurposeFixture : PurposeBase
    {
        /// <summary>Declares a second purpose at method level.</summary>
        [Benchmark]
        [BenchmarkCategory("Diagnostic")]
        public void Work() => throw new InvalidOperationException("Unexpected workload execution.");
    }

    /// <summary>Real benchmark metadata for catalog discovery; any workload execution is a test failure.</summary>
    [BenchmarkCategory("Catalog")]
    public class CatalogFixture
    {
        /// <summary>Gets or sets an independently expanded workload parameter.</summary>
        [Params(1, 4)]
        public int Count { get; set; }

        /// <summary>Provides real argument metadata without allowing any measurement.</summary>
        /// <param name="value">The argument selected by BDN.</param>
        /// <returns>Never returns; catalog generation must not execute this method.</returns>
        [Benchmark]
        [Arguments(2)]
        [Arguments(3)]
        [BenchmarkCategory("Screening", "Comparison", "Diagnostic")]
        public int Work(int value) => throw new InvalidOperationException($"Catalog executed {value}.");

        /// <summary>Supplies diagnostic-only metadata without permitting workload execution in tests.</summary>
        /// <returns>Never returns; tests enumerate metadata only.</returns>
        [Benchmark]
        [BenchmarkCategory("Screening", "Comparison", "Diagnostic", "diagnostic-only")]
        public int DiagnosticWork() => throw new InvalidOperationException("Diagnostic workload executed.");
    }
}
