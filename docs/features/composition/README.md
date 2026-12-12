# Composition

宣言を組み立て、型付きの子・プロパティ・テンプレートを設定します。属性付きの定義もこのページのコードから生成されます。

<!-- lumyte:example id=workflow -->
```csharp
using Lumyte.Composition;
using Lumyte.Composition.Sample;
using static Lumyte.Composition.Sample.Compose;

Compose.Definitions.Grid grid = Grid()[Text(with: [Grid.Column(1)])];
Console.WriteLine($"Children: {grid.Children.Count}, Column: {grid.Children[0].AttachedValues["Grid.Column"]}");

Compose.Definitions.ListView<int> list = ListView<int>(with: [ListViewFactory<int>().Select(2)])[1, 2, 3];
Console.WriteLine($"Items: {list.Items.Count}, Selected: {list.Selected}");

Compose.Definitions.Button button = Button()[Button.Background()[Image("sample.jpeg")]];
Console.WriteLine($"Background: {((Compose.Definitions.Image)button.BackgroundChildren[0]).Source}");

var greeting = (Compose.Definitions.FunctionWidget)Greeting(key: "greeting");
Console.WriteLine($"Function: {((Compose.Definitions.Text)greeting.Evaluate()).Content}, Key: {greeting.Key}");
var typed = (Compose.Definitions.FunctionWidget)Typed(7);
if (((Compose.Definitions.Text)typed.Evaluate()).Content != "7")
{
    throw new InvalidOperationException("The generic function host did not evaluate the generated declaration.");
}

int templateCalls = 0;
CompositionSlotAssignment<Compose.Definitions.ListView<int>> itemTemplate = ListViewFactory<int>().Item()[
    (value, owner) => Text(content: $"{++templateCalls}:{value}/{owner.Items.Count}")];
Compose.Definitions.ListView<int> templatedList = ListView<int>()[4, 5, itemTemplate];
if (templateCalls != 0 || ((Compose.Definitions.Text)templatedList.ItemTemplate!(4, templatedList)).Content != "1:4/2" || templateCalls != 1)
{
    throw new InvalidOperationException("Template assignment must defer typed evaluation to the host.");
}

Compose.Definitions.Text fixedThumb = Text(content: "fixed");
Compose.Definitions.Button templatedButton = Button()[Button.Thumb()[fixedThumb]];
if (!ReferenceEquals(fixedThumb, templatedButton.ThumbTemplate!(0)) || !ReferenceEquals(fixedThumb, templatedButton.ThumbTemplate!(1)))
{
    throw new InvalidOperationException("Fixed templates must preserve the original composition identity.");
}

CompositionSlotAssignment<Compose.Definitions.ListView<int>> reusable = ListViewFactory<int>().Item()[
    (value, owner) => Text(content: $"{value}/{owner.Items.Count}")];
Compose.Definitions.ListView<int> otherList = ListView<int>()[1, 2, 3, reusable];
if (((Compose.Definitions.Text)otherList.ItemTemplate!(2, otherList)).Content != "2/3")
{
    throw new InvalidOperationException("Reused templates must receive the evaluating list explicitly.");
}

Console.WriteLine("Templates: typed item/list, fixed thumb, reused assignment passed");
```

## Compose

<!-- lumyte:declarations -->
```csharp
namespace Lumyte.Composition.Sample;

/// <summary>Provides generated factories for the sample definitions.</summary>
public static partial class Compose
{
    /// <summary>Contains component types, separate from same-named factory properties.</summary>
    public static partial class Definitions
    {
        /// <summary>Constructs text from ordinary function parameters.</summary>
        /// <param name="label">The text, including an explicit null.</param>
        /// <param name="onBuild">The notification explicitly invoked by this definition.</param>
        /// <returns>A text node.</returns>
        [Composable]
        public static Widget Greeting(string? label = "hello", Action? onBuild = null)
        {
            onBuild?.Invoke();
            return Compose.Text(content: label);
        }

        /// <summary>Constructs text from a closed generic value.</summary>
        /// <typeparam name="T">The value type.</typeparam>
        /// <param name="value">The value to display.</param>
        /// <returns>A text node.</returns>
        [Composable]
        public static Widget Typed<T>(T value)
            where T : notnull => Compose.Text(content: value.ToString());

        /// <summary>A widget owning its own property storage independently of Composition.</summary>
        [ComposeFunctionAdapter(typeof(FunctionWidget))]
        public abstract class Widget
        {
            /// <summary>Gets or sets the host-defined declaration identity.</summary>
            public string? Key { get; set; }

            /// <summary>Gets widget-owned attached values.</summary>
            public IDictionary<string, object?> AttachedValues { get; } = new Dictionary<string, object?>();

            /// <summary>Gets or sets widget opacity.</summary>
            public float Opacity { get; set; } = 1;
        }

        /// <summary>A sample host that explicitly evaluates generated function declarations.</summary>
        public abstract class FunctionWidget : Widget, ICompositionRebuildable
        {
            /// <summary>Initializes a new instance of the <see cref="FunctionWidget"/> class.</summary>
            protected FunctionWidget()
            {
            }

            /// <summary>Gets the passive recipe registered by the generated factory.</summary>
            public Func<object>? Factory { get; private set; }

            /// <summary>Evaluates a function when the host chooses to do so.</summary>
            /// <returns>The tree returned by the definition.</returns>
            public Widget Evaluate() => Build();

            /// <inheritdoc/>
            void ICompositionRebuildable.SetCompositionFactory(Func<object> factory) => Factory = factory;

            /// <summary>Invokes the application-defined construction function.</summary>
            /// <returns>The application tree.</returns>
            protected abstract Widget Build();
        }

        /// <summary>A container declaring operations on widgets.</summary>
        [Composable]
        public partial class Grid : Widget
        {
            /// <summary>Gets or sets the ordered child widgets.</summary>
            [ComposeContent]
            public IReadOnlyList<Widget> Children { get; set; } = [];

            [ComposeAction]
            private static void Column(Widget target, int value)
            {
                ArgumentOutOfRangeException.ThrowIfNegative(value);
                target.AttachedValues["Grid.Column"] = value;
            }
        }

        /// <summary>A button with ordinary content and a named background slot.</summary>
        [Composable]
        public partial class Button : Widget
        {
            /// <summary>Gets or sets ordinary button content.</summary>
            [ComposeContent]
            public IReadOnlyList<Widget> Children { get; set; } = [];

            /// <summary>Gets the background children owned by this button.</summary>
            public IReadOnlyList<Widget> BackgroundChildren { get; private set; } = [];

            /// <summary>Gets the unevaluated template used by the sample host.</summary>
            public CompositionTemplate<float, Widget>? ThumbTemplate { get; private set; }

            [ComposeSlot]
            private static void Background(Button target, IReadOnlyList<Widget> children) => target.BackgroundChildren = children;

            [ComposeSlot]
            private static void Thumb(Button target, CompositionTemplate<float, Widget> template) => target.ThumbTemplate = template;
        }

        /// <summary>An image widget with a required path.</summary>
        [Composable]
        public partial class Image : Widget
        {
            /// <summary>Gets or initializes the image path.</summary>
            [ComposeParameter]
            public required string Source { get; init; }
        }

        /// <summary>A generic list widget with typed items and operations.</summary>
        /// <typeparam name="T">The item type.</typeparam>
        [Composable]
        public partial class ListView<T> : Widget
            where T : notnull
        {
            /// <summary>Gets or sets the selected item.</summary>
            [ComposeParameter]
            public T Selected { get; set; } = default!;

            /// <summary>Gets or sets the list items.</summary>
            [ComposeContent]
            public IReadOnlyList<T> Items { get; set; } = [];

            /// <summary>Gets the template evaluated with an item and the receiving list declaration.</summary>
            public CompositionTemplate<T, ListView<T>, Widget>? ItemTemplate { get; private set; }

            [ComposeAction]
            private static void Select(ListView<T> target, T value) => target.Selected = value;

            [ComposeSlot]
            private static void Item(ListView<T> target, CompositionTemplate<T, ListView<T>, Widget> template) => target.ItemTemplate = template;
        }

        /// <summary>A text widget receiving initial settings and style operations.</summary>
        [Composable]
        public partial class Text : Widget
        {
            /// <summary>Gets or initializes the text content.</summary>
            [ComposeParameter]
            public string? Content { get; init; } = "untitled";

            [ComposeAction]
            private static void Fade(Widget target, float opacity) => target.Opacity = opacity;

            [ComposeAction]
            private static void Reset(Widget target) => target.Opacity = 1;

            [ComposeAction]
            private static void Tag(Widget target, string key, object? value) => target.AttachedValues[key] = value;
        }
    }
}
```
