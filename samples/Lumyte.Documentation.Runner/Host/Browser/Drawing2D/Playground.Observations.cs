using System.Text.Json;
using Lumyte.Documentation.Examples;

namespace Lumyte.Documentation.Drawing2D.Browser;

/// <summary>Observes runtime events separately from editable Controls state.</summary>
internal sealed partial class Playground
{
    private readonly Dictionary<string, string?> _observations = new(StringComparer.Ordinal);

    internal void Observe(string name, object? value) => _observations[name] = Format(value);

    internal void ResetObservations() => _observations.Clear();

    internal string Snapshot(DrawingExample2D example, VectorShape[]? shapes = null)
    {
        if (shapes is not null && example.AcceptsInput)
        {
            _captureDrawing?.Invoke();
        }

        var state = new Dictionary<string, string?>(_values.Peek(), StringComparer.Ordinal)
        {
            ["_acceptsInput"] = example.AcceptsInput ? "true" : "false",
        };
        if (shapes is not null)
        {
            state["_vector"] = JsonSerializer.Serialize(shapes, BrowserJsonContext.Default.VectorShapeArray);
        }

        foreach (KeyValuePair<string, string?> diagnostic in example.AuditSnapshot)
        {
            state[diagnostic.Key] = diagnostic.Value;
        }

        foreach (KeyValuePair<string, string?> observation in _observations)
        {
            state[observation.Key] = observation.Value;
        }

        return JsonSerializer.Serialize(state, BrowserJsonContext.Default.Values);
    }
}
