# UI：処理中インジケーター（BusyIndicator）

進行中の処理を示します。

## 表示色

`color` で処理中のマークの色を変えます。

<!-- lumyte:example id=try-busy-indicator kind=drawing2d -->
```csharp
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.Show(() =>
    BusyIndicator(automationName: "読み込み中", width: 40, height: 40,
        with: [Align.Center()]));
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
```

## Playground

`color` で読み込み表示の色を変えます。

## 見本の補足

マークは描画時点の表示で、アプリの連続アニメーションとは異なります。

[完了件数が分かるようになったら](../components/progress-bar.md) — 残りの作業量を示せる割合表示に切り替えます。

## 状態とイベント

処理の終了に合わせて取り除きます。アニメーションを進める時計はアプリ側が管理します。

## テーマ・スタイルのリファレンス

`BusyIndicatorStyle.ThemeKey` をThemeまたはUiStyleへ登録できます。個別指定は `style: new BusyIndicatorStyle { ... }` です。nullのプロパティは継承し、部品の `style:` が最後に重なります。

| プロパティ | 型・制約 | 未指定時の標準解決値 | 役割・適用先 |
| --- | --- | --- | --- |
| `Color` | `SRgba<float>?`、各成分0〜1 | `Colors.Primary` | インジケーターの円弧色 |
| `ColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `Color` を供給する参照。解決後は同じ制約を適用 |

円弧の色を設定します。進捗や動作状態はテーマ対象ではありません。

[テーマの定義と優先順位](../styling/theme.md) ／ [部品別対応一覧](../styling/reference.md)

表の値は未指定のまま解決した場合のフォールバックです。Styleオブジェクトの初期値は各項目とも `null`（継承）で、明示した0・透明色は継承ではありません。部品Styleはテーマ → 外側Style → 内側Style → 個別指定の順に重ねます。

同じ項目の固定値とToken参照を同じStyleへ指定した場合は固定値が優先されます。内側Styleの参照は外側の固定値を置き換えます。[トークンの定義と解決](../styling/theme.md#型付きテーマトークン)を参照してください。

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `color` | 青系 | 描画色 |
| `isVisible` | true | 表示の有無 |

## キーボードとアクセシビリティ

表示専用です。操作が必要なら Button などの入力部品と組み合わせ、意味が伝わる名前を付けます。

## 注意点

進捗が判明したら ProgressBar に切り替えると、残量を伝えられます。

## 関連部品

[ProgressBar](progress-bar.md) ／ [Text](text.md) ／ [使い方を組み合わせる](../media.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Media` の BusyIndicator 定義](../../../../src/UI/Lumyte.UI.Media/Compose.BusyIndicator.cs)
