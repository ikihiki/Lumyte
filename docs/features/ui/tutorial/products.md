# UI：商品管理アプリを作る

文具店で「在庫のあるペンを探し、価格を比べ、商品の詳細を確認する」画面を作ります。
[完成例を試す](products.md#example-products-detail) ／ [最初から作る](products.md#example-products-list)

**覚えておくのは、操作で決めたことだけです。** 表示する商品と件数は、商品データと条件から毎回求めます。

## 1. 画面を分けて、まず一覧を作る

画面を「絞り込みと並べ替え」「商品一覧」「件数と詳細へのボタン」に分けます。一覧の中では「商品行」が繰り返されます。
各例はこのページだけで試せます。

まず、ボタンのない一覧で、赤ペンの行に「180 円」「0 点」と並ぶことを確認してください。在庫がない商品も、元の商品データには残します。

<!-- lumyte:example id=products-list kind=drawing2d -->
```csharp
using System;
using System.Linq;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

(string Id, string Name, int Price, int Stock)[] products =
[
    ("P01", "青ペン", 220, 6),
    ("P02", "赤ペン", 180, 0),
    ("N01", "方眼ノート", 140, 3)
];

return UiPreview.WithText(font =>
{
    Widget Row(string name, string price, string stock) =>
        Stack(orientation: UiOrientation.Horizontal, height: 28)[
            Text(value: name, width: 128, layoutProvider: font),
            Text(value: price, width: 88, layoutProvider: font),
            Text(value: stock, width: 72, layoutProvider: font)];

    return Stack(spacing: 6, with: [Padding.All(16)])[
        Row("商品名", "価格", "在庫"),
        Stack(spacing: 6)[products.Select(p =>
            Row(p.Name, $"{p.Price} 円", $"{p.Stock} 点")).ToArray()]
    ];
});
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible product list.");
}
```

`Row` は受け取った文字を横に並べます。見出しにも同じ関数を使うと、列の幅を変えても見出しと商品がそろいます。

## 2. 在庫とキーワードで絞り込む

「在庫のみ」を押すと赤ペンが消え、3 件から 2 件になります。続けて「ペン」を押すと、青ペンだけが残ります。
もう一度「在庫のみ」を押すと、今度は青ペンと赤ペンの 2 件です。

ここでは文字を入力する代わりに、用意した検索語「ペン」をボタンで切り替えます。緑のボタンが有効な条件です。

<!-- lumyte:example id=products-filter kind=drawing2d -->
```csharp
using System;
using System.Linq;
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

(string Id, string Name, int Price, int Stock)[] products =
[
    ("P01", "青ペン", 220, 6),
    ("P02", "赤ペン", 180, 0),
    ("N01", "方眼ノート", 140, 3)
];
var inStock = Signal.Create(false);
var pensOnly = Signal.Create(false);

return UiPreview.WithText(font =>
{
    Widget Filter(string label, Signal<bool> enabled) =>
        Button(width: 96, height: 28, automationName: label,
            onClick: () => enabled.Value = !enabled.Value)[
            Button.Background()[Rectangle(fill: enabled.Value
                ? new SRgba<float>(0.03f, 0.45f, 0.40f, 1)
                : new SRgba<float>(0.14f, 0.23f, 0.32f, 1))],
            Text(value: label, layoutProvider: font, with: [Align.Center()])];

    var matches = products
        .Where(p => !inStock.Value || p.Stock > 0)
        .Where(p => !pensOnly.Value || p.Name.Contains("ペン", StringComparison.Ordinal));
    var rows = matches.ToArray();

    return Stack(spacing: 12, with: [Padding.All(8)])[
        Stack(orientation: UiOrientation.Horizontal, spacing: 8)[
            Filter("在庫のみ", inStock), Filter("「ペン」", pensOnly),
            Text(value: $"{rows.Length} 件", layoutProvider: font)],
        Stack(spacing: 4)[rows.Select(p =>
            Text(value: $"{p.Name}　{p.Price} 円　在庫 {p.Stock} 点",
                height: 28, layoutProvider: font)).ToArray()]
    ];
});
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible product list.");
}
foreach (var point in new System.Numerics.Vector2[] { new(56, 22), new(160, 22), new(56, 22) })
{
    example.MovePointer(point);
    example.Click();
    if (example.Record().Count == 0)
    {
        throw new InvalidOperationException("Expected a visible screen after each click.");
    }
}
if (example.Snapshot.Revision != 3)
{
    throw new InvalidOperationException("Expected 3 handled clicks.");
}
```

二つの条件は別々に切り替えられるので、それぞれに `Signal` を用意します。`onClick` が変えるのは押した方の値だけです。
`Where` を二つ通った商品を `rows` にまとめ、一覧と件数の両方に使います。件数を増減させる処理は要りません。

## 3. 並べ替えても同じ商品を選んでおく

いったん絞り込みを外し、行を押せるようにします。先頭の青ペンを押してから「安い順」を押してください。
青ペンは 3 行目に移りますが、緑の行と「選択：青ペン」は同じ商品を指したままです。

<!-- lumyte:example id=products-selection kind=drawing2d -->
```csharp
using System;
using System.Linq;
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

(string Id, string Name, int Price, int Stock)[] products =
[
    ("P01", "青ペン", 220, 6),
    ("P02", "赤ペン", 180, 0),
    ("N01", "方眼ノート", 140, 3)
];
var cheapestFirst = Signal.Create(false);
var selectedId = Signal.Create<string?>(null);

return UiPreview.WithText(font =>
{
    Widget Choice(string key, string label, bool active, Action click, float width = 96) =>
        Button(key: key, width: width, height: 28, automationName: label, onClick: click)[
            Button.Background()[Rectangle(fill: active
                ? new SRgba<float>(0.03f, 0.45f, 0.40f, 1)
                : new SRgba<float>(0.14f, 0.23f, 0.32f, 1))],
            Text(value: label, layoutProvider: font, with: [Align.Center()])];

    var rows = cheapestFirst.Value ? products.OrderBy(p => p.Price).ToArray() : products;
    var selected = rows.FirstOrDefault(p => p.Id == selectedId.Value);

    return Stack(spacing: 4, with: [Padding.All(8)])[
        Stack(orientation: UiOrientation.Horizontal, spacing: 8)[
            Text(value: selected.Id is null ? "商品を選んでください" : $"選択：{selected.Name}",
                width: 200, layoutProvider: font),
            Choice("sort", "安い順", cheapestFirst.Value,
                () => cheapestFirst.Value = !cheapestFirst.Value)],
        Stack(height: 92, spacing: 4)[rows.Select(p =>
            Choice(p.Id, $"{p.Name}　{p.Price} 円　在庫 {p.Stock} 点",
                p.Id == selectedId.Value, () => selectedId.Value = p.Id, 304)).ToArray()]
    ];
});
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible product list.");
}
foreach (var point in new System.Numerics.Vector2[] { new(150, 54), new(264, 22) })
{
    example.MovePointer(point);
    example.Click();
    if (example.Record().Count == 0)
    {
        throw new InvalidOperationException("Expected a visible screen after each click.");
    }
}
if (example.Snapshot.Revision != 2)
{
    throw new InvalidOperationException("Expected 2 handled clicks.");
}
```

「先頭の行」と覚えていたら、並べ替えたときに選択が方眼ノートに移ってしまいます。そこで、`selectedId` には行番号ではなく品番（青ペンなら `P01`）を保存します。
`Button` の `key` にも同じ品番を渡し、並びが変わってもどの行かを区別できるようにします。

## 4. チャレンジ：詳細を閉じても作業を続けられるようにする

絞り込みと並べ替えを一つの画面にまとめ、「詳細へ」と「一覧に戻る」を追加してください。次の二つができれば完成です。

- 詳細から戻っても、絞り込み、並び順、選んだ商品が変わらない。
- 選んだ商品が絞り込みで隠れたら「詳細へ」も隠れる。条件を外すと元の選択が戻る。

<!-- docs:hint -->

一覧と詳細を切り替える前に、表示中の行から品番で商品を探します。見つからないときも、覚えている品番は消しません。

<!-- docs:answer -->

「在庫のみ」→「青ペン」→「安い順」→「詳細へ」と押します。青ペンの品番、価格、在庫を確認して「一覧に戻る」を押すと、2 件のうち 2 行目の青ペンが選ばれています。

<!-- lumyte:example id=products-detail kind=drawing2d -->
```csharp
using System;
using System.Linq;
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

(string Id, string Name, int Price, int Stock)[] products =
[
    ("P01", "青ペン", 220, 6),
    ("P02", "赤ペン", 180, 0),
    ("N01", "方眼ノート", 140, 3)
];
var inStock = Signal.Create(false);
var pensOnly = Signal.Create(false);
var cheapestFirst = Signal.Create(false);
var selectedId = Signal.Create<string?>(null);
var showDetail = Signal.Create(false);

return UiPreview.WithText(font =>
{
    Widget Choice(string key, string label, bool active, Action click, float width = 96) =>
        Button(key: key, width: width, height: 28, automationName: label, onClick: click)[
            Button.Background()[Rectangle(fill: active
                ? new SRgba<float>(0.03f, 0.45f, 0.40f, 1)
                : new SRgba<float>(0.14f, 0.23f, 0.32f, 1))],
            Text(value: label, layoutProvider: font, with: [Align.Center()])];

    var matches = products
        .Where(p => !inStock.Value || p.Stock > 0)
        .Where(p => !pensOnly.Value || p.Name.Contains("ペン", StringComparison.Ordinal));
    var rows = (cheapestFirst.Value ? matches.OrderBy(p => p.Price) : matches).ToArray();
    var selected = rows.FirstOrDefault(p => p.Id == selectedId.Value);

    if (showDetail.Value && selected.Id is not null)
    {
        return Stack(spacing: 8, with: [Padding.All(12)])[
            Text(value: $"{selected.Name}（{selected.Id}）", height: 24, layoutProvider: font),
            Text(value: $"価格：{selected.Price} 円", height: 24, layoutProvider: font),
            Text(value: $"在庫：{selected.Stock} 点", height: 24, layoutProvider: font),
            Choice("back", "一覧に戻る", false, () => showDetail.Value = false, 128)
        ];
    }

    Widget footer = selected.Id is null
        ? Text(value: $"{rows.Length} 件　商品を選んでください", layoutProvider: font)
        : Stack(orientation: UiOrientation.Horizontal, spacing: 8)[
            Text(value: $"{rows.Length} 件　{selected.Name}", width: 200, layoutProvider: font),
            Choice("detail", "詳細へ", false, () => showDetail.Value = true)];

    return Stack(spacing: 4, with: [Padding.All(8)])[
        Stack(orientation: UiOrientation.Horizontal, spacing: 8)[
            Choice("stock", "在庫のみ", inStock.Value, () => inStock.Value = !inStock.Value),
            Choice("pens", "「ペン」", pensOnly.Value, () => pensOnly.Value = !pensOnly.Value),
            Choice("sort", "安い順", cheapestFirst.Value,
                () => cheapestFirst.Value = !cheapestFirst.Value)],
        Stack(height: 92, spacing: 4)[rows.Select(p =>
            Choice(p.Id, $"{p.Name}　{p.Price} 円　在庫 {p.Stock} 点",
                p.Id == selectedId.Value, () => selectedId.Value = p.Id, 304)).ToArray()],
        footer
    ];
});
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible product list.");
}
foreach (var point in new System.Numerics.Vector2[]
{
    new(56, 22), new(150, 54), new(264, 22), new(264, 150), new(76, 122),
    new(56, 22), new(150, 86), new(56, 22), new(56, 22), new(264, 150), new(76, 122)
})
{
    example.MovePointer(point);
    example.Click();
    if (example.Record().Count == 0)
    {
        throw new InvalidOperationException("Expected a visible screen after each click.");
    }
}
if (example.Snapshot.Revision != 11)
{
    throw new InvalidOperationException("Expected 11 handled clicks.");
}
```

続けて「在庫のみ」を解除し、赤ペンを選んでから「在庫のみ」をオン、オフと切り替えます。赤ペンと一緒に「詳細へ」が消えて、また現れます。

`showDetail` はどちらの画面を見せるかだけを表します。条件や品番は画面を組み立てる関数の外に置いたので、戻るときに値をコピーし直す必要はありません。
`FirstOrDefault` は表示中の `rows` に該当する商品がないと、`Id` が `null` の組を返します。そのときは「詳細へ」を表示しません。`selectedId` には赤ペンの品番が残っているので、条件を外すと再び赤ペンが選ばれます。

<!-- docs:end -->

## 学習を続ける

- [状態とイベント](../concepts/state.md)：何を保存し、何を計算するかを復習します。
- [項目と単一選択](../collections.md) ／ [表と列の操作](../data-grid.md)：選択や表の表示に専用の部品を使います。
- [DesktopとBrowserで起動する](launch.md)：設定画面を例に、プレビューの外で動かす方法を確認します。
- [ゲームの画面を作る](game.md)：別の題材で画面づくりを試します。
