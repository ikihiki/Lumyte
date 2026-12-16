using System.Text.Json.Serialization;

namespace Lumyte.Documentation.Drawing2D.Browser;

[JsonSerializable(typeof(BrowserState))]
[JsonSerializable(typeof(PlaygroundOptions))]
internal sealed partial class BrowserJsonContext : JsonSerializerContext;
