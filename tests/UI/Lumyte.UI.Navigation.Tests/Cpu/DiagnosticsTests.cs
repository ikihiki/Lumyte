using System.Text.Json;
using Lumyte.UI.Application.Navigation.Diagnostics;
using Xunit;

namespace Lumyte.UI.Navigation.Tests;

/// <summary>Checks real diagnostic jobs and metadata across one capacity-preserving publication.</summary>
public sealed partial class DiagnosticsTests
{
    /// <summary>Rejects incompatible observation formats before clients reuse their target identifiers.</summary>
    /// <param name="json">An incompatible state document.</param>
    [Theory]
    [InlineData("{\"schemaVersion\":2,\"windows\":[]}")]
    [InlineData("{\"schemaVersion\":1,\"windows\":[],\"extra\":true}")]
    [InlineData("{\"schemaVersion\":1,\"schemaVersion\":1,\"windows\":[]}")]
    [InlineData("{\"schemaVersion\":1,\"windows\":{}}")]
    [InlineData("{\"schemaVersion\":\"1\",\"windows\":[]}")]
    public void InvalidObservationSchemasAreRejected(string json) => Assert.Throws<JsonException>(() => UiNavigationStateSchema.Parse(json));
}
