# UI：4. Signalで状態を管理する

設定画面を作る · 4 / 8

通知の有効・無効を一つの状態から表示します。このページだけで試せます。

## 操作と結果

「通知を切り替える」を2回押すと、オンを経て最初のオフに戻ります。

<!-- lumyte:example id=settings-state kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;

var notify = Signal.Create(false);

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Text(value: notify.Value ? "通知：オン" : "通知：オフ", layoutProvider: font),
        Button(width: 192, height: 40, automationName: "通知を切り替える",
            onClick: () => notify.Value = !notify.Value)[
            Button.Background()[Rectangle(fill: new SRgba<float>(0.10f, 0.36f, 0.65f, 1))],
            Text(value: "通知を切り替える", layoutProvider: font, with: [Align.Center()])
        ]
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
```

## コードの読み方

`Signal.Create` は画面を組み立てる関数の外に置きます。値を読み取った部分は更新されますが、状態そのものは同じです。「リセット」を押すと作り直されます。

## 学習を続ける

[前へ：配置と余白を整える](layout.md) ／ [全8回の目次](../tutorial.md) ／ [次へ：入力部品を追加する](inputs.md)
