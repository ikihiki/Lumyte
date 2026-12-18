namespace Lumyte.Documentation.Examples.Observatory;

/// <summary>A synthetic event correlated with the metric scenario.</summary>
/// <param name="Second">Scenario-relative second.</param>
/// <param name="Severity">Display severity.</param>
/// <param name="Service">Source service.</param>
/// <param name="Message">Readable event.</param>
public sealed record ShopEvent(int Second, string Severity, string Service, string Message);
