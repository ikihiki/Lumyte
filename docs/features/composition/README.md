# Composition

## 親と子を組み合わせる

上の青いボタンを押すと、下のオレンジの帯が左右の列を移動します。
親の `Grid` に列幅を、子の `Rectangle` にどの列へ置くかを指定します。

<!-- lumyte:example id=cell kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;

var column = Signal.Create(0);
return UiPreview.Show(() => Stack(spacing: 12)[
    Button(width: 100, height: 40, onClick: () => column.Value = 1 - column.Value)[
        Rectangle(width: 100, height: 40, fill: SRgba<float>.Blue)],
    Grid(columns: new UiGridTrack[] { new(140), new(140) }, height: 60)[
        Rectangle(width: 100, height: 40, fill: SRgba<float>.Orange,
            with: [Grid.Cell(column: column.Value)])]
]);
```

<!-- lumyte:verify -->
```csharp
example.MovePointer(new(26, 28));
example.Click();
if (example.Snapshot.Revision != 1 || example.Record().Count == 0)
{
    throw new InvalidOperationException("The widget must receive the click and draw its result.");
}
```

丸括弧は部品の設定、角括弧は子の並びです。`with` では親に向けた配置指定などを追加できます。
ほかの配置方法は[レイアウト](../ui/layout.md)で試せます。

## 手元での実行と検証

宣言を組み立て、型付きの子・プロパティ・テンプレートを設定します。属性付きの定義もこのページのコードから生成されます。

## 実行環境と操作

`Compose.Definitions.Grid` 内で、ノードを操作する静的メソッドに属性を付ける。

```csharp
[ComposeAction]
private static void Column(Widget target, int value)
{
    ArgumentOutOfRangeException.ThrowIfNegative(value);
    target.AttachedValues["Grid.Column"] = value;
}
```

Generator が専用デリゲート型の静的ファクトリプロパティと、そのデリゲートへの `Column(int value)` 拡張を生成する。拡張は `Action<Widget>` を返し、with が生成ノードへ適用したときに元のメソッドを実行する。

```csharp
using Lumyte.Composition.Sample;
using static Lumyte.Composition.Sample.Compose;

var grid = Grid()[Text(with: [Grid.Column(1)])];
int column = (int)grid.Children[0].AttachedValues["Grid.Column"]!;
```

保存領域はサンプルの Widget が所有する。Lumyte.Composition は値を保存せず、保存形式も要求しない。負の値の拒否も宣言メソッドが適用時に行う。Get/Set/Clear は生成しない。

同じ属性で、プロパティだけを書き換えるメソッドや、追加引数がゼロ/複数の操作も扱える。サンプルに Fade、Reset、Tag を含めている。

```csharp
var text = Text(with: [Text.Fade(0.5f), Text.Tag("color", "red")]);
Text.Reset()(text);
```

### ビルドと実行

```sh
source tools/setup/activate.sh
mkdir -p artifacts/nuget
dotnet build Lumyte.slnx -c Release
dotnet test Lumyte.slnx -c Release --no-build
dotnet run --project samples/Lumyte.Documentation.Runner -c Release --no-build -- --id features/composition/README.md#workflow
```

出力は `Children: 1, Column: 1`。

### プロジェクトからの参照

契約ライブラリは通常参照、Generator は Analyzer として参照する。このサンプルの csproj に具体例を記載している。

NuGet から使う場合は `Lumyte.Composition` と `Lumyte.Composition.Generators` を導入し、後者には `PrivateAssets="all"` を付ける。Generator パッケージは `analyzers/dotnet/cs` に DLL を配置する。外部への公開は行っていない。

初期対応は非 generic な public partial component を public static partial factory の public static partial Definitions 内に置く形である。ComposeAction メソッドは private 可、static void、参照型対象を先頭引数に取り、残りは通常の必須引数とする。async、generic、ref/out/in、params、optional、属性付き同名 overload は `LYC001` で報告する。このサンプルは UI の描画や入力を扱わず、Composition の構築・評価契約だけを実行する。

ジェネリックな定義は `ListView<int>()` として構築する。型に対応するデリゲートを取得して操作を追加する場合は、`ListViewFactory<int>().Select(2)` を利用する。

```csharp
var list = ListView<int>(with: [ListViewFactory<int>().Select(2)])[1, 2, 3];
```

名前付きスロットは静的メソッドに `[ComposeSlot]` を付けて定義する。

```csharp
var button = Button()[Button.Background()[Image("sample.jpeg")]];
var mixed = Button()[Text(), Button.Background()[Image("sample.jpeg")]];
```

子要素はスロット指定で捕捉し、外側のButtonへ適用する。保存領域と置換処理はButton側で定義する。

### 静的な構築関数

DefinitionsのGreetingとTypedは、クラスを定義せず静的関数へComposableを付けています。戻り値の基底WidgetがComposeFunctionAdapterでFunctionWidgetを指定し、生成された宣言をサンプルhostのEvaluateで実行します。生成factoryの呼出し自体はbodyを実行しません。

```csharp
var declaration = (Compose.Definitions.FunctionWidget)Greeting(key: "greeting");
Compose.Definitions.Widget result = declaration.Evaluate();
```

このhostはUIやOSなどの実行基盤を参照しません。状態や購読を保持する場合の寿命もhost側で定義します。

[関数factoryのADR](../../adr/composition/COMPOSITION-0005-function-factories.md)

### 型付きテンプレート Slot

`CompositionTemplate` は 1〜16 引数を受け取って構成を返す delegate です。最後の型引数が戻り値の型になります。Slot の第二引数にこの型を指定すると、Generator が型付きラムダを受け取る入口を生成します。

```csharp
[ComposeSlot]
private static void Item(
    ListView<T> target, CompositionTemplate<T, ListView<T>, Widget> template)
    => target.ItemTemplate = template;

// using static Compose;
var list = ListView<int>()[
    4, 5,
    ListViewFactory<int>().Item()[
        (value, owner) => Text(content: $"{value}/{owner.Items.Count}")
    ]
];
```

Slot の適用は delegate を渡すだけで、評価はホストが `list.ItemTemplate!(4, list)` のように明示的に行います。自身を含むすべての引数はホストが渡し、自動注入・購読・結果のキャッシュは行いません。

固定の構成も同じインデクサーへ直接指定できます。サンプルでは `Button()[Button.Thumb()[Text(content: "fixed")]]` と書けます。式は指定時に評価され、引数を無視して同じ構成を返す delegate として保存されます。複製はしないため、複数接続先の所有権はホストの規則に従います。

入口は null の delegate と null の固定構成を拒否します。裸の null がオーバーロード間で曖昧になる場合は、C# の通常の規則に従って型を明示する必要があります。テンプレートの評価で返される null と例外はそのままホストへ渡します。

## 実行コード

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

## 操作拡張の名前空間

部品の factory と宣言型は元の名前空間に置いたまま、Slot と ComposeAction の拡張だけを共通の名前空間へ配置できる。
`ComposableAttribute.ExtensionsNamespace` に有効な名前空間を指定する。省略時は従来どおり宣言の名前空間を使う。

```csharp
[Composable(ExtensionsNamespace = "Application.Components")]
public partial class CustomControl
{
    // 部品の設定と Slot の宣言は従来どおり定義する。
}
```

この断片は属性の指定例であり、部品は通常どおり公開の static partial factory の Definitions 内に定義する。
利用側は `using Application.Components;` で操作拡張を参照する。同じ拡張の転送コピーを別の名前空間へ追加する必要はない。
