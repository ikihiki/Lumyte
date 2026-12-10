using System.Text.Json.Serialization;

namespace Lumyte.Documentation.Browser;

[JsonSerializable(typeof(BrowserState))]
internal sealed partial class BrowserJsonContext : JsonSerializerContext;
