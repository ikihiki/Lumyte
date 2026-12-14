using System.Text.Json.Serialization;

namespace Lumyte.Documentation.Drawing2D.Browser;

[JsonSerializable(typeof(BrowserState))]
internal sealed partial class BrowserJsonContext : JsonSerializerContext;
