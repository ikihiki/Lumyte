namespace Lumyte.Documentation.Examples;

/// <summary>Defines a documented user action shared by hosts and scenarios.</summary>
/// <param name="Id">Stable action identifier.</param>
/// <param name="Label">Visible button label.</param>
/// <param name="Apply">The synchronous model operation.</param>
public sealed record SignalExampleAction(string Id, string Label, Action Apply);
