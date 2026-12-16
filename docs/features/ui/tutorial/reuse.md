# UI：6. 部品を関数に分ける

設定画面を作る · 6 / 8

通知音と音楽で同じつまみを再利用します。このページだけで試せます。

## 操作と結果

上のつまみを押しても、下の音量は変わりません。

<!-- lumyte:example id=settings-reuse kind=drawing2d -->
```csharp
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

var alert = Signal.Create(65d);
var music = Signal.Create(30d);

return UiPreview.WithText(font =>
{
    Lumyte.UI.Compose.Definitions.Widget Volume(string name, Signal<double> value) =>
        Stack(spacing: 4)[
            Text(value: $"{name} {value.Value}%", layoutProvider: font),
            Slider(max: 100, step: 5, value: value.Value, width: 224,
                height: 28, automationName: name, onChanged: v => value.Value = v)];
    return Stack(spacing: 12, with: [Padding.All(12)])[
        Volume("通知音", alert), Volume("音楽", music)];
});
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
```

## コードの読み方

独立させるものは Signal、共通にするものは関数です。同じ Signal を両方に渡すと二つが同期します。より長い寿命の扱いは[関数コンポーネント](../functions.md)へ進みます。

## 学習を続ける

[前へ：入力部品を追加する](inputs.md) ／ [全8回の目次](../tutorial.md) ／ [次へ：確認画面に進む](navigation.md)
