using System.Text.Json.Serialization;

namespace Lumyte.Documentation.Signals.Browser;

[JsonSerializable(typeof(SignalBrowserState))]
internal partial class SignalBrowserJsonContext : JsonSerializerContext
{
}
