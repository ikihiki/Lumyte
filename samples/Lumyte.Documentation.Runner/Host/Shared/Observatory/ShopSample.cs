namespace Lumyte.Documentation.Examples.Observatory;

/// <summary>One synthetic second. Rates are requests/second; latency is milliseconds.</summary>
/// <param name="Second">Scenario-relative second.</param>
/// <param name="Requests">Total request rate.</param>
/// <param name="ClientErrors">4xx rate.</param>
/// <param name="ServerErrors">5xx rate.</param>
/// <param name="P50">Median latency.</param>
/// <param name="P95">95th percentile latency.</param>
/// <param name="P99">99th percentile latency.</param>
/// <param name="Instances">Provisioned instance count.</param>
/// <param name="Degraded">Whether the original instances are degraded.</param>
public sealed record ShopSample(int Second, double Requests, double ClientErrors, double ServerErrors, double P50, double P95, double P99, int Instances, bool Degraded);
