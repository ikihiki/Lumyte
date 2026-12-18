# UIテーマ：実行中にテーマを切り替える

テーマは不変なので、選択した値をSignal等のアプリ状態に保持し、新しい宣言を構築して切り替えます。Themeスコープ自体はSignalを受け取るAPIではありません。

## ボタンで切り替える

背景Rectangleと標準Buttonを同じテーマで切り替えます。背景はThemeが自動でクリアするのではなく、明示的にSurface色を使います。

<!-- lumyte:example id=switch-theme kind=drawing2d -->
```csharp
using Lumyte.Signals;
using Lumyte.UI;
using Lumyte.UI.Styling;
using static Lumyte.UI.Compose;

var dark = Signal.Create(false);
return UiPreview.WithText(_ =>
{
    UiTheme theme = dark.Value ? StandardThemes.Dark : StandardThemes.Light;
    return Theme(theme)[Panel()[
        Rectangle(fill: theme.Colors.Surface, width: 320, height: 180),
        Button(key: "theme-toggle", width: 180, height: 48,
            onClick: () => dark.Value = !dark.Value,
            with: [Align.Center()])[
            Text(value: "テーマを切り替える", with: [Align.Center()])]
    ]];
});
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected themed content.");
}
example.MovePointer(new(160, 90));
example.Click();
if (example.Snapshot.Revision == 0 || example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a theme change after clicking.");
}
```

`UiPreview` は見本のroot builderのSignal読み取りを追跡します。アプリで既に生成した部分木だけを切り替える場合は、通常の `Compute<Widget>(() => Theme(selected.Value)[BuildContent()])` 等の再構築経路を使います。各回に新しい宣言を作り、表示中のWidgetを書き換えません。

## 状態を保持する条件

同じ型・key・親・slotで構築すればElementを保持します。テーマ選択をkeyへ含めてしまうと別の寿命になり、入力中の状態やfocusもリセットされ得ます。
Buttonの押下状態、TextBoxの文書等と、見た目のテーマ選択は別の状態として扱ってください。

文字サイズを変える場合は再レイアウトになります。同じサービスと編集Elementを保つ文字設定の変更はfocusをキャンセルしませんが、サービスの交換や部品の無効化は別の入力寿命の変更です。

## 自動アニメーションではない

テーマを切り替えても、色や角丸が自動補間されるわけではありません。動きを付けたい場合は、[アニメーション](../../animation/README.md)やアニメーション値を使い、対応する直接引数・再構築経路へ値を供給します。OSの配色設定との連動もアプリ／host側で選択します。

## 意図した色に変わらないとき

1. その部品がテーマを参照するか、[対応一覧](reference.md)で確認する。
2. 内側Themeが別のテーマを選んでいないか確認する。
3. 外側／内側Styleや部品の直接指定が優先されていないか確認する。
4. Buttonの明示Backgroundや、Textとは別の文字描画経路でないか確認する。
5. 値だけを変えて表示中の宣言を再構築していない、という状態でないか確認する。

[スコープ](scopes.md) ／ [定義](theme.md) ／ [Buttonの状態色](button.md)
