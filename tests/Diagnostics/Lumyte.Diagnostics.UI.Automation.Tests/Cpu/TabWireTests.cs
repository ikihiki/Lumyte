using System.Text.Json;
using Lumyte.Diagnostics.UI.Automation.Contracts;
using Xunit;

namespace Lumyte.Diagnostics.UI.Automation.Tests;

/// <summary>Freezes old shapes while exposing retained panels through schema eight.</summary>
public sealed partial class TabWireTests
{
    /// <summary>New roles and actions require eight; unknown fields remain closed.</summary>
    [Fact]
    public void ExpansionSchemaIsClosedAndVersioned()
    {
        var plan = new UiRemotePlan(8, "expand", [new("role", Role: "expander")]);
        Assert.True(UiRemoteSchema.IsAction(UiRemoteSchema.ParsePlan(UiRemoteSchema.SerializePlan(plan))));
        Assert.Throws<JsonException>(() => UiRemoteSchema.SerializePlan(plan with { SchemaVersion = 7 }));
        Assert.Throws<JsonException>(() => UiRemoteSchema.ParsePlan("{\"schemaVersion\":8,\"kind\":\"expand\",\"locator\":[{\"kind\":\"role\",\"role\":\"expander\"}],\"isExpanded\":true}"));
    }
}
