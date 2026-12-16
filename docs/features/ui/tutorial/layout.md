# UI：3. 配置と余白を整える

設定画面を作る · 3 / 8

画面の外周、見出しと操作欄、二つのボタンの間に別々の余白を取ります。このページだけで試せます。

## 操作と結果

下のボタンを交互に押し、どちらの処理が呼ばれたか確認してください。

<!-- lumyte:example id=settings-layout kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;

var status = Signal.Create("設定");

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Text(value: status.Value, layoutProvider: font),
        Stack(orientation: UiOrientation.Horizontal, spacing: 8)[
            Button(width: 108, height: 40, onClick: () => status.Value = "保存しました")[
                Button.Background()[Rectangle(fill: new SRgba<float>(0.1f, 0.36f, 0.65f, 1))],
                Text(value: "保存", layoutProvider: font, with: [Align.Center()])],
            Button(width: 124, height: 40, onClick: () => status.Value = "変更なし")[
                Text(value: "キャンセル", layoutProvider: font, with: [Align.Center()])]]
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

外側は `Padding.All(16)`、縦の間隔は12、横の間隔は8です。幅を割り振る場合は [Flex](../components/flex.md) に置き換えます。

## 学習を続ける

[前へ：文字とボタンを表示する](actions.md) ／ [全8回の目次](../tutorial.md) ／ [次へ：Signalで状態を管理する](state.md)
