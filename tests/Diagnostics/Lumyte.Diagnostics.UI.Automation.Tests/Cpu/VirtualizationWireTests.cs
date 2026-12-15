using System.Text.Json;
using Lumyte.Diagnostics.UI.Automation.Contracts;
using Xunit;

namespace Lumyte.Diagnostics.UI.Automation.Tests;

/// <summary>Exercises owner-scoped keys through typed HTTP and the ordinary server input lease.</summary>
public sealed partial class VirtualizationWireTests
{
    /// <summary>Frozen schemas cannot interpret item keys as test IDs or new input commands.</summary>
    [Fact]
    public void ItemQueriesRequireTenAndClosedFields()
    {
        for (int version = 1; version <= 9; version++)
        {
            var plan = new UiRemotePlan(version, "count", [new("test-id", Value: "list"), new("item-key", Value: "999")]);
            Assert.Throws<JsonException>(() => UiRemoteSchema.ParsePlan(UiRemoteSchema.SerializePlan(plan)));
        }

        var valid = new UiRemotePlan(10, "bring-item", [new("test-id", Value: "list"), new("item-key", Value: "999")]);
        Assert.True(UiRemoteSchema.IsAction(UiRemoteSchema.ParsePlan(UiRemoteSchema.SerializePlan(valid))));
        Assert.Throws<JsonException>(() => UiRemoteSchema.ParsePlan(UiRemoteSchema.SerializePlan(valid with { Locator = [new("item-key", Value: "999")] })));
        Assert.Throws<JsonException>(() => UiRemoteSchema.ParsePlan(UiRemoteSchema.SerializePlan(valid with { Locator = [new("test-id", Value: "list"), new("item-key", Value: new string('a', 257))] })));
    }
}
