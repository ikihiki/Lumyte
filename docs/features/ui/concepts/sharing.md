# UI：状態の共有と導出値

同じ見た目を再利用することと、同じ値を使うことは別です。まず、どの操作でどの表示が変わるべきかを決めます。

## 独立した状態と共有した状態を比べる

1. 右を 2 回押します。左は 0、右は 2 です。
2. 「左の値を共有」をオンにし、右を押します。両方が 1 になります。
3. 共有をオフにします。右の 2 はどうなったでしょうか。

<!-- lumyte:example id=linked-counters kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;
using static Lumyte.UI.Controls.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

var left = Signal.Create(0);
var right = Signal.Create(0);
var linked = Signal.Create(false);

return UiPreview.WithText(font =>
{
    Widget Count(string name, Signal<int> value) =>
        Button(width: 128, height: 44, onClick: () => value.Value++)[
            Button.Background()[Rectangle(fill: new SRgba<float>(0.1f, 0.36f, 0.65f, 1))],
            Text(value: $"{name} {value.Value}", layoutProvider: font, with: [Align.Center()])];
    return Stack(spacing: 12, with: [Padding.All(12)])[
        Switch(isOn: linked.Value, height: 32, onChanged: v => linked.Value = v)[
            Text(value: "左の値を共有", layoutProvider: font)],
        Stack(orientation: UiOrientation.Horizontal, spacing: 12)[
            Count("左", left), Count("右", linked.Value ? left : right)]
    ];
});
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0) throw new InvalidOperationException("Missing initial drawing.");
example.MovePointer(new(200, 78));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 1) throw new InvalidOperationException("Expected click 1: linked-counters.");
example.MovePointer(new(200, 78));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 2) throw new InvalidOperationException("Expected click 2: linked-counters.");
example.MovePointer(new(24, 26));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 3) throw new InvalidOperationException("Expected click 3: linked-counters.");
example.MovePointer(new(200, 78));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 4) throw new InvalidOperationException("Expected click 4: linked-counters.");
example.MovePointer(new(24, 26));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 5) throw new InvalidOperationException("Expected click 5: linked-counters.");
```

`Count("右", linked.Value ? left : right)` が切り替えるのは、数字のコピーではなく読み書きする相手です。
`right` は親が持ち続けているので、共有を解除すると 2 が再び現れます。

表示と更新を子に任せたくないときは、値とコールバックを別々に渡します。例えば `Switch` は `isOn` で現在値を受け、`onChanged` で親に変更を知らせます。

## 合計を状態にしない

ノートは 1 冊 120 円。冊数を変えれば合計も決まります。`Signal` を二つ作り、クリック時に両方へ書き込む必要はありません。

<!-- lumyte:example id=derived-total kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;
var count = Signal.Create(1);
var total = Signal.Computed(() => count.Value * 120);
return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Button(width: 164, height: 40, onClick: () => count.Value++)[
            Button.Background()[Rectangle(fill: new SRgba<float>(0.06f, 0.41f, 0.46f, 1))],
            Text(value: "ノートを追加", layoutProvider: font, with: [Align.Center()])],
        Text(value: $"{count.Value} 冊 ／ 計 {total.Value} 円", layoutProvider: font)
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0) throw new InvalidOperationException("Missing initial drawing.");
example.MovePointer(new(44, 32));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 1) throw new InvalidOperationException("Expected click 1: derived-total.");
example.MovePointer(new(44, 32));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 2) throw new InvalidOperationException("Expected click 2: derived-total.");
```

一か所で掛けるだけなら、表示時に直接計算して構いません。`Signal.Computed` は複数の場所で同じ計算を使う場合に便利です。[再計算のタイミング](../../signals/README.md#派生値を作る)も確認できます。

## チャレンジ：単価が変わったら？

<!-- docs:hint -->

合計ではなく、ユーザーが選べる数を増やします。

<!-- docs:answer -->

単価を `var price = Signal.Create(120);` とし、`Signal.Computed(() => count.Value * price.Value)` にします。どちらを変えても合計を読み直せます。

<!-- docs:end -->

次は [UseSignal と key](lifecycle.md) で、親に値を渡さずに部品自身が覚える方法を試します。
