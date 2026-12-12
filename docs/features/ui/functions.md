# UI：関数コンポーネント

SignalとUseSignalで関数コンポーネントを更新します。入力、状態の保持、型付きプロパティを確認します。

<!-- lumyte:example id=workflow -->
```csharp
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Functions.Sample.CounterUi;

var label = Signal.Create("Count");
int notified = -1;
using var surface = new UiSurface(Counter(label, onChanged: value => notified = value, key: "main"));
surface.SetViewport(new(120, 40));
surface.UpdateLayout();
surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(1, 1)));
surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Up, new(1, 1)));
label.Value = "Updated";
surface.UpdateTree();
Check("Updated: 1");
if (notified != 1)
{
    throw new InvalidOperationException("The callback did not receive the local signal value.");
}

surface.Rebuild(Counter("Rebuilt", start: 99, key: "main"));
surface.UpdateTree();
Check("Rebuilt: 1");
surface.Rebuild(Counter("New identity", start: 99, key: "other"));
surface.UpdateTree();
Check("New identity: 99");
var context = new UiContextKey<string>();
int initializations = 0;
string Initialize()
{
    initializations++;
    return "!";
}

using var provided = new UiSurface(Lumyte.UI.Compose.Provide(context, "Provided", ContextCounter(context, Initialize)));
provided.Rebuild(Lumyte.UI.Compose.Provide(context, "Updated", ContextCounter(context, Initialize)));
provided.UpdateTree();
var outer = (UiFunctionElement)provided.RootElement;
var inner = (UiFunctionElement)outer.Content;
if (initializations != 1 || inner.Content.Widget.AutomationName != "Updated!: 0")
{
    throw new InvalidOperationException("Common Use state or nested context propagation failed.");
}

Console.WriteLine("Function widgets passed: common Use state, inherited context, nested functions, static factories, pointer callback, reactive parameters, persistent local signals and key reset.");

void Check(string expected)
{
    var function = (UiFunctionElement)surface.RootElement;
    if (function.Content.Widget.AutomationName != expected)
    {
        throw new InvalidOperationException($"Expected {expected}, received {function.Content.Widget.AutomationName}.");
    }
}
```

## CounterUi

<!-- lumyte:declarations -->
```csharp
using Lumyte.Composition;
using Lumyte.Signals;
using static Lumyte.UI.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

namespace Lumyte.UI.Functions.Sample;

/// <summary>Contains application factories generated from static functions.</summary>
public static partial class CounterUi
{
    /// <summary>Contains only ordinary construction functions, without custom widget subclasses.</summary>
    public static partial class Definitions
    {
        /// <summary>Reads inherited context and retains a custom hook value before returning another function.</summary>
        /// <param name="context">The label context.</param>
        /// <param name="initialize">The first-build suffix factory.</param>
        /// <returns>A nested counter declaration.</returns>
        [Composable(Factory = "CounterUi")]
        public static Widget ContextCounter(UiContextKey<string> context, Func<string> initialize)
        {
            string suffix = Use(initialize);
            return CounterUi.Counter(UseContext(context) + suffix, key: "inner");
        }

        /// <summary>Builds a counter from current parameters and persistent local state.</summary>
        /// <param name="label">The current label.</param>
        /// <param name="start">The initial counter value.</param>
        /// <param name="onChanged">The optional change callback.</param>
        /// <returns>The button representing this function's current UI.</returns>
        [Composable(Factory = "CounterUi")]
        public static Widget Counter(string label, int start = 0, Action<int>? onChanged = null)
        {
            Signal<int> count = UseSignal(start);
            return Button(width: 120, height: 40, automationName: $"{label}: {count.Value}", onClick: () =>
            {
                count.Value++;
                onChanged?.Invoke(count.Peek());
            });
        }
    }
}
```
