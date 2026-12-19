using System.Numerics;
using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using Lumyte.Documentation.Examples;
using Lumyte.Input.Abstractions;
using Lumyte.UI;

namespace Lumyte.Documentation.Drawing2D.Browser;

/// <summary>Delivers bounded input data to interactive UI examples.</summary>
internal sealed partial class Program
{
    [JSExport]
    internal static async Task<string> InteractAsync(int id, string data, int width, int height)
    {
        if (data.Length > 4096)
        {
            throw new ArgumentException("Input payload is too large.", nameof(data));
        }

        Program session = _sessions[id];
        Playground? playground = session._playground;
        if (playground is null && !session._example.AcceptsInput)
        {
            throw new InvalidOperationException("This example does not accept raw input.");
        }

        using var document = JsonDocument.Parse(data);
        JsonElement input = document.RootElement;
        string kind = input.GetProperty("kind").GetString() ?? string.Empty;
        if (kind == "viewport")
        {
            session._example.SetViewport(new(input.GetProperty("width").GetSingle(), input.GetProperty("height").GetSingle()));
        }
        else if (kind == "reset")
        {
            playground?.ResetObservations();
            DrawingExample2D replacement = playground?.Create(session._key) ?? DrawingExampleCatalog.Create(session._key);
            session._example.Dispose();
            session._example = replacement;
        }
        else
        {
            UiInput value;
            if (kind == "blur")
            {
                value = new UiFocusLostInput();
            }
            else if (kind == "key")
            {
                if (!Enum.TryParse(input.GetProperty("key").GetString(), out Key key) || !Enum.IsDefined(key))
                {
                    throw new ArgumentException("Unknown key.", nameof(data));
                }

                int modifiers = input.GetProperty("modifiers").GetInt32();
                if ((modifiers & ~15) != 0)
                {
                    throw new ArgumentException("Unknown modifiers.", nameof(data));
                }

                value = new UiKeyInput(key, input.GetProperty("down").GetBoolean(), input.GetProperty("repeat").GetBoolean(), (UiModifiers)modifiers);
            }
            else
            {
                float x = input.GetProperty("x").GetSingle();
                float y = input.GetProperty("y").GetSingle();
                if (!float.IsFinite(x) || !float.IsFinite(y))
                {
                    throw new ArgumentException("Nonfinite pointer.", nameof(data));
                }

                var position = new Vector2(x, y);
                if (kind == "wheel")
                {
                    float dx = input.GetProperty("dx").GetSingle();
                    float dy = input.GetProperty("dy").GetSingle();
                    if (!float.IsFinite(dx) || !float.IsFinite(dy))
                    {
                        throw new ArgumentException("Nonfinite wheel.", nameof(data));
                    }

                    value = new UiWheelInput(position, new(dx, dy));
                }
                else if (kind == "pointer"
                    && Enum.TryParse(input.GetProperty("phase").GetString(), out UiPointerPhase phase) && Enum.IsDefined(phase)
                    && Enum.TryParse(input.GetProperty("device").GetString(), out UiPointerDevice device) && Enum.IsDefined(device)
                    && input.GetProperty("id").GetInt64() is >= 0 and var pointerId)
                {
                    value = new UiPointerInput(pointerId, phase, position) { Device = device };
                }
                else
                {
                    throw new ArgumentException("Unknown input.", nameof(data));
                }
            }

            session._example.Dispatch(value);
        }

        return playground is null
            ? await session.DispatchAsync("frame", 0, 0, width, height)
            : await session.RenderPlaygroundAsync(playground, width, height);
    }
}
