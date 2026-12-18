# Lumyte.UI

標準 UI の集約プロジェクト。通常のアプリはこのプロジェクトを参照し、`Lumyte.UI.Compose` からレイアウト、標準部品、メディアとテーマの入口を利用する。

```csharp
using Lumyte.UI;
using Lumyte.UI.Styling;
using static Lumyte.UI.Compose;

using var surface = new UiSurface(Theme(StandardThemes.Dark)[
    Stack()[Button(onClick: Save)[Rectangle(width: 12, height: 12)]]
]);
```

`Save` の実装はアプリが所有する。文字サービスはUIホストのDIから供給し、UI定義には渡さない。フォント設定は `UiTheme.Typography` に含め、局所変更は `Style(new UiStyle { Text = new() { FontSize = 18 } })[...]` で値だけを指定する。テーマはフォントや GPU 資源を所有しない。

集約 factory は各モジュールの factory へ委譲し、同じ具体的な宣言型を返す。ラッパー Widget や別の入力対象は追加しない。型を直接参照する場合は所有モジュールの `Compose.Definitions` を使う。

## 拡張

独自部品は `Lumyte.UI.Core` と必要な機能プロジェクトだけを参照できる。標準部品を継承せず、`Lumyte.UI.ControlPrimitives.ButtonElementBase<TWidget>` などの共通 Element 基盤から実装する。共通動作は UI 定義へ配置する部品ではない。

- `Lumyte.UI.Core`: 所有権、Element、入力、Focus、レイアウト、Context。
- `Lumyte.UI.ControlPrimitives`: 外観を持たない部品の共通動作と幾何。
- `Lumyte.UI.Controls`: 標準の表示付き部品。
- `Lumyte.UI.Media`: 文字、画像、アイコン。
- `Lumyte.UI.Styling`: 不変テーマと型付きスタイル登録。

環境依存の Window、ブラウザー、GPU ホストは別途参照する。下位プロジェクトはこの集約プロジェクトへ依存しない。
