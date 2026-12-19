namespace Lumyte.Documentation.Examples.Observatory;

/// <summary>Pure, seekable demo source; no network, wall clock, mutable RNG or UI dependency.</summary>
/// <param name="seed">Stable source identity.</param>
public sealed class ShopScenario(int seed = 42)
{
    /// <summary>Length of the finite incident replay in seconds.</summary>
    public const int Duration = 900;

    /// <summary>Gets the incident markers. The returned collection cannot mutate the scenario.</summary>
    public IReadOnlyList<ShopEvent> Events { get; } = Array.AsReadOnly<ShopEvent>([
        new(180, "INFO", "storefront", "Sale started"),
        new(360, "WARN", "database", "Connection pool saturated"),
        new(540, "INFO", "autoscaler", "Scaling from 4 to 8 instances"),
        new(720, "INFO", "checkout", "Latency recovered"),
    ]);

    /// <summary>Samples an exact second independently of query order and playback speed.</summary>
    /// <param name="second">Inclusive offset from zero through Duration.</param>
    /// <returns>One correlated observation.</returns>
    public ShopSample Sample(int second)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(second);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(second, Duration);
        double sale = Math.Clamp((second - 180) / 45d, 0, 1);
        double incident = second < 360 ? 0 : second < 480 ? (second - 360) / 120d : Math.Clamp((720 - second) / 240d, 0, 1);
        uint hash = unchecked(((uint)second + ((uint)seed * 747796405u)) * 2891336453u);
        hash ^= hash >> 16;
        double noise = ((hash % 1001) / 1000d) - 0.5;
        double requests = 720 + (sale * 530) + (noise * 25);
        double p50 = 80 + (incident * 220) + (noise * 4);
        double p95 = 150 + (incident * 700) + (noise * 8);
        double p99 = 220 + (incident * 1150) + (noise * 12);
        return new(second, requests, requests * 0.025, requests * (0.002 + (incident * 0.05)), p50, p95, p99, second >= 540 ? 8 : 4, incident > 0.1);
    }

    /// <summary>Queries a closed interval with deterministic, bounded extrema-preserving output.</summary>
    /// <param name="start">First source second.</param>
    /// <param name="end">Last source second.</param>
    /// <param name="maxPoints">Output budget, at least four.</param>
    /// <returns>Ordered original observations, preserving each bucket's p95 extrema.</returns>
    /// <remarks>Source evaluation is O(range seconds); only result storage is bounded. This demo is not a remote database.</remarks>
    public IReadOnlyList<ShopSample> Query(int start, int end, int maxPoints)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(end, Duration);
        ArgumentOutOfRangeException.ThrowIfLessThan(end, start);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxPoints, 4);
        int buckets = Math.Max(1, maxPoints / 4);
        int width = Math.Max(1, (int)Math.Ceiling((end - start + 1d) / buckets));
        var result = new List<ShopSample>();
        for (int first = start; first <= end; first += width)
        {
            int last = Math.Min(end, first + width - 1);
            ShopSample low = Sample(first);
            ShopSample high = low;
            for (int second = first + 1; second <= last; second++)
            {
                ShopSample point = Sample(second);
                if (point.P95 < low.P95)
                {
                    low = point;
                }

                if (point.P95 > high.P95)
                {
                    high = point;
                }
            }

            foreach (int second in new[] { first, low.Second, high.Second, last }.Distinct().Order())
            {
                result.Add(Sample(second));
            }
        }

        return result.AsReadOnly();
    }
}
