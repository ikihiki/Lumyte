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

## モダンテーマ

Themeを指定しない通常の部品も、`StandardThemes.Light` の外観を自動使用します。
`Theme(StandardThemes.Dark)[...]` でダークテーマへ切り替えられます。
互換用の旧外観は `LegacyThemes.Light`／`LegacyThemes.Dark` で明示指定できます。
`ModernThemes.Light`／`Dark` は標準テーマと同じ共有トークンを使用し、
青緑のアクセントとニュートラルな面、共通の角丸・選択マーク・余白を標準部品へ適用する。
`StandardThemes` が既定の新しい外観です。以前の外観が必要な場合だけ `LegacyThemes` を指定します。明示的な背景スロットとStyleの上書きは維持します。

```csharp
var theme = ModernThemes.Dark
    .With(ModernThemes.Radius, 10f)
    .With(ThemeTokens.Colors.Primary, new Lumyte.Mathematics.Colors.SRgba<float>(0.3f, 0.8f, 0.7f, 1));
using var surface = new UiSurface(Theme(theme)[
    Stack(spacing: 16)[Button(width: 160, height: 40), CheckBox(isChecked: true)]
]);
```

`ModernThemes` は集約ライブラリ側に配置し、下位のStylingからControlsへの依存を作らない。
色は意味トークン、寸法は `Radius`・`MarkSize`・`SwitchSize`・`Gap` で共有し、
部品のStyleと局所Styleによる上書きも維持する。Button・選択部品・Slider・RangeSlider・
ScrollBar・ProgressBar・ComboBox・CollectionItem・DataGrid・TextBox・ImeCandidate・MenuItem・BusyIndicatorの型付きレシピを登録する。
角丸対応部品は共通の4論理単位へ統一し、Switchも同じRadiusトークンに追従する。
RadioButtonは円形を維持する。専用ThemeKeyのないレイアウト・画像・チャート・WebViewなどは、
背景や系列の色をアプリ側で明示指定する（[部品別対応](../../../docs/features/ui/styling/reference.md)）。
文字サービスとフォントは従来どおりホストが所有する。

一覧画像の元SVGは、実部品のCPU描画コマンドから以下で再生成できる。
見出しとラベルは一覧用SVGの注釈であり、GPUホストのスクリーンショットではない。

```sh
LUMYTE_THEME_CAPTURE="$PWD/artifacts/modern-theme" dotnet test tests/UI/Lumyte.UI.Styling.Tests -c Release --filter ModernThemeTests
```

### 複合コントロールのサーフェス

Expander・TabItem・TabView・Menu・DialogContent・Toastは
`ControlSurfaceStyle` の部品別キーから背景・状態色・枠・角丸を解決する。
`ModernThemes` はこれらのキーにもレシピを登録する。
従来の `StandardThemes` では未登録の面は透明のままになる。

```csharp
var theme = ModernThemes.Light.With(ControlSurfaceStyle.ExpanderKey,
    new ControlSurfaceStyle { CornerRadiusToken = ModernThemes.Radius, BorderWidth = 1,
        BorderColorToken = ThemeTokens.Colors.Outline });
using var surface = new UiSurface(Theme(theme)[
    Expander(isExpanded: true)[
        Expander.Header()[Text(value: "表示設定")],
        Expander.Content()[Text(value: "内容")]
    ]
]);
```

解決順はTheme → 局所UiStyle → 部品のstyle引数。固定値は同じプロパティの
トークン指定より優先し、Themeの差し替えは既存Elementの描画へ反映する。
TabItemの選択色・Expander／TabItemのホバーと押下色はヘッダーだけに適用する。
枠は内側に描画するが、余白・寸法・入力対象は変えない。
子の不透明な背景は従来どおりテーマ背景を覆う。
Dialog／Popup本体はホストの所有であり、表示内容のDialogContent等にテーマを適用する。
Tooltipの別SurfaceやWebView内部のページを、このスタイルで暗黙に変更することはない。
