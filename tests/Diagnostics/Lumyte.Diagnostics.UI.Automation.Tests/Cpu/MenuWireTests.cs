using System.Text.Json;
using Lumyte.Diagnostics.UI.Automation.Contracts;
using Xunit;

namespace Lumyte.Diagnostics.UI.Automation.Tests;

/// <summary>Freezes schemas one through eight while exposing menu roles in schema nine.</summary>
public sealed partial class MenuWireTests
{
    /// <summary>New roles and actions require eight; unknown fields remain closed.</summary>
    [Fact]
    public void MenuSchemaIsClosedAndVersioned()
    {
        var plan = new UiRemotePlan(9, "check", [new("role", Role: "menuitem")]);
        Assert.True(UiRemoteSchema.IsAction(UiRemoteSchema.ParsePlan(UiRemoteSchema.SerializePlan(plan))));
        Assert.Throws<JsonException>(() => UiRemoteSchema.SerializePlan(plan with { SchemaVersion = 8 }));
        Assert.Throws<JsonException>(() => UiRemoteSchema.ParsePlan("{\"schemaVersion\":8,\"kind\":\"expand\",\"locator\":[{\"kind\":\"role\",\"role\":\"expander\"}],\"isExpanded\":true}"));
    }

    /// <summary>Raw role queries are closed and require schema nine.</summary>
    /// <param name="role">A new closed role.</param>
    [Theory]
    [InlineData("menu")]
    [InlineData("menuitem")]
    [InlineData("tooltip")]
    public void RawRolesRequireSchemaNine(string role)
    {
        string tail = ",\"kind\":\"count\",\"locator\":[{\"kind\":\"role\",\"role\":\"" + role + "\"}]}";
        Assert.Throws<JsonException>(() => UiRemoteSchema.ParsePlan("{\"schemaVersion\":8" + tail));
        Assert.Equal(9, UiRemoteSchema.ParsePlan("{\"schemaVersion\":9" + tail).SchemaVersion);
        Assert.Throws<JsonException>(() => UiRemoteSchema.ParsePlan("{\"schemaVersion\":13" + tail));
    }
}
