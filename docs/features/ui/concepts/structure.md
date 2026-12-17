# UI：条件と繰り返し

表示するものは、データから選びます。個々の行を探して表示・非表示を切り替える必要はありません。

## 絞り込みと行の作成を分ける

「完了のみ」をオンにすると原稿だけが残り、オフにすると三つに戻ります。
`Where` は行の選択、`Select` は選んだデータから部品を作る処理です。

<!-- lumyte:example id=filtered-rows kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;
using System.Linq;
using static Lumyte.UI.Controls.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

var onlyReady = Signal.Create(false);
var tasks = new[] { ("原稿", true), ("校正", false), ("入稿", false) };

return UiPreview.WithText(font =>
{
    Widget Row(string name, bool ready) =>
        Text(key: name, value: ready ? $"{name}：完了" : $"{name}：作業中", layoutProvider: font);
    var visible = tasks.Where(t => !onlyReady.Value || t.Item2);
    return Stack(spacing: 10, with: [Padding.All(12)])[
        Switch(isOn: onlyReady.Value, height: 32, onChanged: v => onlyReady.Value = v)[
            Text(value: "完了のみ", layoutProvider: font)],
        Stack(spacing: 6)[visible.Select(t => Row(t.Item1, t.Item2)).ToArray()]
    ];
});
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0) throw new InvalidOperationException("Missing initial drawing.");
example.MovePointer(new(24, 26));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 1) throw new InvalidOperationException("Expected click 1: filtered-rows.");
example.MovePointer(new(24, 26));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 2) throw new InvalidOperationException("Expected click 2: filtered-rows.");
```

## 文字だけ変えるか、子ごと外すか

`ready ? ... : ...` は同じ行の文言を変えます。一方、絞り込みで外した行はツリーに存在しません。
入力途中の内容を絞り込み後も残すなら、その行の外に保存します。

この例では名前が重複せず変わらないので `key: name` としました。改名できる場合は、名前ではなく変わらない ID を使います。
数が多い場合は全件を部品にせず、[仮想化](../virtualization.md)を検討します。

## チャレンジ：件数を手動で更新すべき？

<!-- docs:hint -->

条件を変える場所が二つになったら、手動の加算で正しい値を保てるでしょうか。

<!-- docs:answer -->

件数は絞り込んだ結果から求めます。[商品管理アプリ](../tutorial/products.md)で選択と並べ替えを加えてみましょう。

<!-- docs:end -->

次は[部品を関数に分ける](../functions.md)へ進みます。
