# UI：2. 文字とボタンを表示する

設定画面を作る · 2 / 8

操作とその結果を区別します。このページだけで試せます。

## 操作と結果

「保存」を押すと文言だけが変わります。実ファイルは作りません。

<!-- lumyte:example id=settings-actions kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;

var saved = Signal.Create(false);

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Button(width: 128, height: 40, automationName: "保存",
            onClick: () => saved.Value = true)[
            Button.Background()[Rectangle(fill: new SRgba<float>(0.10f, 0.36f, 0.65f, 1))],
            Text(value: "保存", layoutProvider: font, with: [Align.Center()])
        ],
        Text(value: saved.Value ? "保存しました" : "未保存", layoutProvider: font)
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
example.MovePointer(new(40, 32));
example.Click();
if (example.Snapshot.Revision == 0 || example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected the control to handle the click and render.");
}
```

## コードの読み方

`Button.Background()` に背景、通常の子に文字を渡します。`onClick` が保存結果を更新します。文字を押しても背景を押しても同じボタンが処理します。

## 学習を続ける

[前へ：最初の画面を作る](screen.md) ／ [全8回の目次](../tutorial.md) ／ [次へ：配置と余白を整える](layout.md)
