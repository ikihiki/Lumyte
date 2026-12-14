using System.Text.Json;
using Lumyte.Diagnostics.UI.Automation.Contracts;
using Xunit;

namespace Lumyte.Diagnostics.UI.Automation.Tests;

/// <summary>Checks the closed UI JSON envelope independently of UI, native code and transport serialization.</summary>
public sealed partial class SchemaTests
{
    /// <summary>Checks unknown/duplicate/type-confused fields cannot become input operations.</summary>
    /// <param name="json">Malformed or unsupported JSON.</param>
    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"schemaVersion\":1,\"kind\":\"snapshot\",\"locator\":[],\"actorId\":\"admin\"}")]
    [InlineData("{\"schemaVersion\":1,\"kind\":\"snapshot\",\"kind\":\"click\",\"locator\":[]}")]
    [InlineData("{\"schemaVersion\":13,\"kind\":\"snapshot\",\"locator\":[]}")]
    [InlineData("{\"schemaVersion\":1,\"kind\":\"snapshot\",\"locator\":[],\"position\":{\"x\":0,\"y\":0}}")]
    [InlineData("{\"schemaVersion\":1,\"kind\":\"click\",\"locator\":[{\"kind\":\"test-id\",\"value\":\"save\"}],\"position\":{\"x\":-1,\"y\":0}}")]
    [InlineData("{\"schemaVersion\":1,\"kind\":\"press\",\"locator\":[{\"kind\":\"test-id\",\"value\":\"save\"}],\"key\":\"enter\"}")]
    [InlineData("{\"schemaVersion\":1,\"kind\":\"press\",\"locator\":[{\"kind\":\"test-id\",\"value\":\"save\"}],\"key\":\"Enter\",\"modifiers\":[\"Shift\",\"Shift\"]}")]
    [InlineData("{\"schemaVersion\":1,\"kind\":\"expect\",\"locator\":[{\"kind\":\"role\",\"role\":\"button\"}],\"predicate\":\"visible\",\"count\":0}")]
    [InlineData("{\"schemaVersion\":1,\"kind\":\"click\",\"locator\":[{\"kind\":\"test-id\",\"value\":\"save\",\"value\":\"other\"}]}")]
    public void RejectsInvalidPlans(string json) => Assert.Throws<JsonException>(() => UiRemoteSchema.ParsePlan(json));

    /// <summary>Checks wheel input is versioned, finite and requires input authority.</summary>
    [Fact]
    public void ScrollPlansRequireVersionFiveAndFiniteDelta()
    {
        var plan = new UiRemotePlan(5, "scroll", [new("test-id", "viewport")], Position: new(-20, 40));
        UiRemotePlan parsed = UiRemoteSchema.ParsePlan(UiRemoteSchema.SerializePlan(plan));
        Assert.True(UiRemoteSchema.IsAction(parsed));
        Assert.Equal(plan.Position, parsed.Position);
        Assert.Throws<JsonException>(() => UiRemoteSchema.SerializePlan(plan with { SchemaVersion = 4 }));
        Assert.Throws<JsonException>(() => UiRemoteSchema.SerializePlan(plan with { Position = null }));
    }

    /// <summary>Raw JSON rejects nonfinite doubles and finite doubles outside the float delta range.</summary>
    /// <param name="number">The raw JSON numeric token.</param>
    [Theory]
    [InlineData("1e999")]
    [InlineData("-1e999")]
    [InlineData("3.5e38")]
    [InlineData("-3.5e38")]
    public void RawScrollDeltaMustFitFiniteFloat(string number) => Assert.Throws<JsonException>(() => UiRemoteSchema.ParsePlan("{\"schemaVersion\":5,\"kind\":\"scroll\",\"locator\":[{\"kind\":\"test-id\",\"value\":\"viewport\"}],\"position\":{\"x\":" + number + ",\"y\":0}}"));

    /// <summary>Checks canonical modifier normalization, explicit nullable fields and copied arrays.</summary>
    [Fact]
    public void CanonicalPlansAreDetachedAndStable()
    {
        string[] modifiers = ["Shift", "Control"];
        var original = new UiRemotePlan(1, "press", [new("role", Role: "button", Name: "保存")], Key: "Enter", Modifiers: modifiers);
        string canonical = UiRemoteSchema.SerializePlan(original);
        modifiers[0] = "Alt";
        UiRemotePlan parsed = UiRemoteSchema.ParsePlan(canonical);
        Assert.Equal(["Control", "Shift"], parsed.Modifiers!);
        Assert.Equal(canonical, UiRemoteSchema.SerializePlan(parsed));
        Assert.True(UiRemoteSchema.IsAction(parsed));
    }

    /// <summary>Checks large payloads, query depth and nonfinite or unrepresentable coordinates are rejected.</summary>
    [Fact]
    public void RejectsUnboundedPlans()
    {
        Assert.Throws<JsonException>(() => UiRemoteSchema.ParsePlan(new string(' ', 32769)));
        var deep = new UiRemotePlan(1, "click", Enumerable.Repeat(new UiRemoteLocatorStep("test-id", "save"), 9).ToArray());
        Assert.Throws<JsonException>(() => UiRemoteSchema.SerializePlan(deep));
        Assert.Throws<JsonException>(() => UiRemoteSchema.SerializePlan(Harness.Plan("click") with { Position = new(double.MaxValue, 0) }));
        Assert.Throws<ArgumentException>(() => UiRemoteSchema.SerializePlan(Harness.Plan("click") with { Position = new(double.NaN, 0) }));
    }

    /// <summary>Checks versioned text fields and candidate identities stay closed and bounded.</summary>
    [Fact]
    public void TextAndCandidatePlansRequireTheirSchemaAndExplicitFields()
    {
        var fill = new UiRemotePlan(2, "fill", [new("test-id", Value: "editor")], Text: "かな😀");
        Assert.True(UiRemoteSchema.IsAction(UiRemoteSchema.ParsePlan(UiRemoteSchema.SerializePlan(fill))));
        Assert.Throws<JsonException>(() => UiRemoteSchema.SerializePlan(fill with { SchemaVersion = 1 }));
        Assert.Throws<JsonException>(() => UiRemoteSchema.SerializePlan(fill with { Text = null }));
        Assert.Throws<JsonException>(() => UiRemoteSchema.SerializePlan(fill with { Kind = "click" }));
        var candidate = new UiRemotePlan(3, "ime-select", [], Candidate: new(Guid.NewGuid(), "1", "2", "3"), CandidateIndex: 0);
        Assert.True(UiRemoteSchema.IsAction(UiRemoteSchema.ParsePlan(UiRemoteSchema.SerializePlan(candidate))));
        Assert.Throws<JsonException>(() => UiRemoteSchema.SerializePlan(candidate with { SchemaVersion = 2 }));
        Assert.Throws<JsonException>(() => UiRemoteSchema.SerializePlan(candidate with { CandidateIndex = -1 }));
        Assert.Throws<JsonException>(() => UiRemoteSchema.SerializePlan(candidate with { Candidate = candidate.Candidate! with { Revision = "03" } }));
    }

    /// <summary>Checks ordinary input authorization does not expose text or permit document mutation.</summary>
    [Fact]
    public void TextPermissionsDefaultToDenied()
    {
        using var h = new Harness();
        Guid control = h.Acquire();
        Assert.Equal("text-input-disabled", h.Start(new(3, "fill", [new("test-id", Value: "editor")], Text: "private"), control).Code);
        Assert.Equal("text-inspection-disabled", h.Start(new(3, "expect-value", [new("test-id", Value: "editor")], Text: "private")).Code);
        Assert.Equal("text-inspection-disabled", h.Start(new(3, "ime-candidates", [])).Code);
    }

    /// <summary>Checks v4 desired-state operations retain strict version and field boundaries.</summary>
    [Fact]
    public void SelectionPlansAreClosedVersionFourActions()
    {
        foreach (string kind in new[] { "check", "uncheck", "select-option" })
        {
            var plan = new UiRemotePlan(4, kind, [new("test-id", Value: "choice")], OptionKey: kind == "select-option" ? "日本語" : null);
            Assert.True(UiRemoteSchema.IsAction(UiRemoteSchema.ParsePlan(UiRemoteSchema.SerializePlan(plan))));
            foreach (int version in new[] { 1, 2, 3 })
            {
                Assert.Throws<JsonException>(() => UiRemoteSchema.SerializePlan(plan with { SchemaVersion = version }));
            }

            Assert.Throws<JsonException>(() => UiRemoteSchema.SerializePlan(plan with { Position = new(0, 0) }));
            Assert.Throws<JsonException>(() => UiRemoteSchema.SerializePlan(plan with { Text = "secret" }));
            Assert.Throws<JsonException>(() => UiRemoteSchema.SerializePlan(plan with { Key = "Enter" }));
        }

        foreach (string role in new[] { "togglebutton", "checkbox", "switch", "radiogroup", "radiobutton" })
        {
            var query = new UiRemotePlan(4, "count", [new("role", Role: role)]);
            Assert.False(UiRemoteSchema.IsAction(UiRemoteSchema.ParsePlan(UiRemoteSchema.SerializePlan(query))));
            Assert.Throws<JsonException>(() => UiRemoteSchema.SerializePlan(query with { SchemaVersion = 3 }));
        }

        var select = new UiRemotePlan(4, "select-option", [new("test-id", Value: "group")]);
        foreach (string? key in new[] { null, string.Empty, " ", new string('a', 257) })
        {
            Assert.Throws<JsonException>(() => UiRemoteSchema.SerializePlan(select with { OptionKey = key }));
        }

        Assert.Throws<JsonException>(() => UiRemoteSchema.SerializePlan(select with { Kind = "check", OptionKey = "a" }));
        Assert.Throws<JsonException>(() => UiRemoteSchema.ParsePlan("{\"schemaVersion\":3,\"kind\":\"snapshot\",\"locator\":[],\"optionKey\":null}"));
        Assert.Throws<JsonException>(() => UiRemoteSchema.ParsePlan("{\"schemaVersion\":4,\"kind\":\"select-option\",\"locator\":[{\"kind\":\"test-id\",\"value\":\"group\"}],\"optionKey\":\"a\",\"optionKey\":\"b\"}"));
    }

    /// <summary>Checks desired-state actions cannot be submitted through observation authority.</summary>
    [Fact]
    public void SelectionCannotEscalateObservation()
    {
        using var h = new Harness();
        foreach (string kind in new[] { "check", "uncheck", "select-option" })
        {
            var plan = new UiRemotePlan(4, kind, [new("test-id", Value: "save")], OptionKey: kind == "select-option" ? "a" : null);
            Assert.NotEqual("success", h.Start(plan).Status);
        }
    }

    /// <summary>Finite scalar/range commands require version 6 and cannot carry unrelated fields.</summary>
    [Fact]
    public void NumericPlansAreFiniteClosedVersionSixCommands()
    {
        var scalar = new UiRemotePlan(6, "set-value", [new("test-id", Value: "scalar")], NumericValue: double.MaxValue);
        Assert.True(UiRemoteSchema.IsAction(UiRemoteSchema.ParsePlan(UiRemoteSchema.SerializePlan(scalar))));
        UiRemotePlan range = scalar with { Kind = "set-range", NumericValue = -double.MaxValue, NumericUpper = double.MaxValue };
        Assert.True(UiRemoteSchema.IsAction(UiRemoteSchema.ParsePlan(UiRemoteSchema.SerializePlan(range))));
        foreach (int version in new[] { 1, 2, 3, 4, 5 })
        {
            Assert.Throws<JsonException>(() => UiRemoteSchema.SerializePlan(range with { SchemaVersion = version }));
            Assert.Throws<JsonException>(() => UiRemoteSchema.SerializePlan(new(version, "count", [new("role", Role: "slider")])));
            Assert.Throws<JsonException>(() => UiRemoteSchema.ParsePlan("{\"schemaVersion\":" + version + ",\"kind\":\"snapshot\",\"locator\":[],\"numericValue\":null}"));
        }

        Assert.Throws<JsonException>(() => UiRemoteSchema.SerializePlan(scalar with { NumericValue = null }));
        Assert.Throws<JsonException>(() => UiRemoteSchema.SerializePlan(scalar with { NumericUpper = 2 }));
        Assert.Throws<JsonException>(() => UiRemoteSchema.SerializePlan(range with { NumericValue = 2, NumericUpper = 1 }));
        Assert.Throws<JsonException>(() => UiRemoteSchema.SerializePlan(range with { Text = "private" }));
        Assert.Throws<JsonException>(() => UiRemoteSchema.SerializePlan(range with { Position = new(0, 0) }));
        Assert.Throws<ArgumentException>(() => UiRemoteSchema.SerializePlan(scalar with { NumericValue = double.NaN }));
        Assert.Throws<ArgumentException>(() => UiRemoteSchema.SerializePlan(scalar with { NumericValue = double.PositiveInfinity }));
        using var h = new Harness();
        Assert.NotEqual("success", h.Start(scalar).Status);
    }

    /// <summary>Raw numeric overflow, strings, unknown and duplicate fields are rejected before input.</summary>
    /// <param name="token">The raw JSON token.</param>
    [Theory]
    [InlineData("1e999")]
    [InlineData("-1e999")]
    [InlineData("\"NaN\"")]
    [InlineData("\"Infinity\"")]
    [InlineData("null")]
    public void RawNumericCommandsRejectNonfiniteTokens(string token) => Assert.Throws<JsonException>(() => UiRemoteSchema.ParsePlan("{\"schemaVersion\":6,\"kind\":\"set-value\",\"locator\":[{\"kind\":\"test-id\",\"value\":\"scalar\"}],\"numericValue\":" + token + "}"));
}
