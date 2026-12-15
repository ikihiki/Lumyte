using System.Text.Json;
using Lumyte.Diagnostics.UI.Automation.Contracts;
using Xunit;

namespace Lumyte.Diagnostics.UI.Automation.Tests;

/// <summary>Freezes old snapshot shapes while exposing actual collection roles in seven.</summary>
public sealed partial class CollectionWireTests
{
    /// <summary>Accepts new roles only in the new schema.</summary>
    [Fact]
    public void CollectionRoleRequiresSeven()
    {
        Assert.Throws<JsonException>(() => UiRemoteSchema.ParsePlan("{\"schemaVersion\":6,\"kind\":\"count\",\"locator\":[{\"kind\":\"role\",\"role\":\"listbox\"}]}"));
        Assert.Equal(7, UiRemoteSchema.ParsePlan("{\"schemaVersion\":7,\"kind\":\"count\",\"locator\":[{\"kind\":\"role\",\"role\":\"listbox\"}]}").SchemaVersion);
    }
}
