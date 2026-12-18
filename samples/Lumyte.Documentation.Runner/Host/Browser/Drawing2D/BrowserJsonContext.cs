using System.Text.Json.Serialization;

namespace Lumyte.Documentation.Drawing2D.Browser;

[JsonSerializable(typeof(BrowserState))]
[JsonSerializable(typeof(VectorShape[]))]
[JsonSerializable(typeof(PlaygroundStory))]
[JsonSerializable(typeof(Dictionary<string, string?>), TypeInfoPropertyName = "Values")]
internal sealed partial class BrowserJsonContext : JsonSerializerContext;
