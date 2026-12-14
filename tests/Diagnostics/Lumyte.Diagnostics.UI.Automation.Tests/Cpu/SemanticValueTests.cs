using System.Text.Json;
using Lumyte.Diagnostics.UI.Automation.Contracts;
using Xunit;

namespace Lumyte.Diagnostics.UI.Automation.Tests;

/// <summary>Checks read-only media semantics through runtime mapping and the typed wire client.</summary>
public sealed partial class SemanticValueTests
{
    /// <summary>Checks added snapshot fields remain optional for earlier payloads and unknown operations stay closed.</summary>
    [Fact]
    public void OptionalFieldsPreserveEarlierPayloadsAndClosedPlans()
    {
        var node = new UiRemoteNode("1", null, null, null, "image", new(0, 0, 1, 1), new(0, 0, 1, 1), true, true, true, false, false, false, false, []);
        string json = JsonSerializer.Serialize(new UiRemoteSnapshot(Guid.NewGuid(), "1", [node]), UiAutomationJsonContext.Default.UiRemoteSnapshot);
        json = json.Replace(",\"value\":null", string.Empty, StringComparison.Ordinal).Replace(",\"isIndeterminate\":false", string.Empty, StringComparison.Ordinal);
        UiRemoteNode parsed = Assert.Single(JsonSerializer.Deserialize(json, UiAutomationJsonContext.Default.UiRemoteSnapshot)!.Nodes);
        Assert.Null(parsed.Value);
        Assert.False(parsed.IsIndeterminate);
        Assert.Throws<JsonException>(() => UiRemoteSchema.SerializePlan(new(1, "set-value", [new("role", Role: "progressbar")])));
        Assert.Throws<JsonException>(() => UiRemoteSchema.SerializePlan(new(1, "count", [new("role", Role: "unknown")])));
    }
}
