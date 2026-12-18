# UIテーマ：文字の設定とフォントの供給

文字の見た目を選ぶ値と、実際にフォントを読み込んで整形するサービスを分離します。テーマを切り替えるために、各Textへフォントサービスを渡し直す必要はありません。

## 適用対象

`Text`・`TextBox`・`NumericBox`・`ImeCandidateView` が `Typography.Body` と `UiStyle.Text` を参照します。文字サービスは、表示用 `ITextLayoutProvider` と編集用 `IUiTextLayoutProvider` をUIホストが供給します。

ChartAxesやChartLegend等のラベルサービス、準備済みIcon glyph、WebView内の文字は別経路です。すべての文字描画にこのTypographyが自動適用されるわけではありません。

## TextStyleの全項目

| 項目 | 型・単位 | 値の制約 | 標準Bodyの解決値 |
| --- | --- | --- | --- |
| `Foreground` | `SRgba<float>?`、文字色 | 有限、各成分0〜1 | Colors.OnSurface |
| `FontFamily` | `string?`、登録済みファミリー名 | 指定時は空文字・空白のみ不可 | null：hostの選択 |
| `FontSize` | `float?`、論理emサイズ | 有限、0より大きい | 16 |
| `FontWeight` | `float?` | 有限、1〜1000 | 400 |
| `Italic` | `bool?` | true／false／継承 | false |
| `LineHeight` | `float?`、行高倍率 | 有限、0より大きい | 1.2 |
| `LetterSpacing` | `float?`、符号付き論理単位 | 有限、絶対値1024以下 | 0 |

各null値は継承です。nullを設定して外側の指定を解除することはできません。別の値を明示するか、スコープを分けます。
`FontWeight = 600` で実際にどのfont faceを選べるかは、hostが登録したフォントとエンジンの選択に依存します。存在しない太字の品質をテーマが保証するものではありません。

## Body・Heading・Label

| 役割 | 標準の指定値 | 自動選択 |
| --- | --- | --- |
| Body | サイズ16、太さ400、斜体false、行高1.2、字間0 | 対応Text・編集部品の既定値 |
| Heading | サイズ24、太さ600、行高1.2 | なし。Styleへ明示的に渡す |
| Label | サイズ14、太さ500、行高1.2 | なし。Styleへ明示的に渡す |

HeadingとLabelの未指定プロパティは、適用した場所のBodyや外側Styleから継承します。ButtonだからLabel、先頭のTextだからHeadingという自動判定はありません。

```csharp
using Lumyte.UI.Styling;
using static Lumyte.UI.Compose;

var theme = StandardThemes.Light;
var heading = new UiStyle { Text = theme.Typography.Heading };
var body = Style(heading)[Text(value: "設定")];
```

## サイズ変更が影響するもの

対応する文字設定は表示だけでなく、折り返し、内容寸法、編集用のcaret・selection位置、IME候補の文字配置に使われます。サイズが大きくなると親のレイアウトも変わるため、固定高さの入力欄では欠けやすい点に注意してください。

既存の編集宣言へのContext更新だけで文字設定を変える場合、Elementと編集文書の寿命は維持されます。文字サービスそのものの交換、編集対象の差し替え、無効化等は別の入力寿命の変更です。

## 文字色の解決

文字色は `Colors.OnSurface` → `Typography.Body.Foreground` → 外側から内側の `UiStyle.Text.Foreground` の順です。標準Parleyの表示・編集アダプターはこの色を整形結果のpaintへ渡します。明示的なリッチテキストrun paintはその指定を優先します。独自providerを使う場合も、渡されたTextStyleを反映してください。

Buttonの子TextをOnPrimaryへ自動変更することはありません。必要なラベルの部分木へ `Style(new UiStyle { Text = new() { Foreground = theme.Colors.OnPrimary } })[Text(...)]` を適用します。

IME候補の行色は `ImeCandidateStyle.Foreground`／`SelectedForeground` です。選択範囲・キャレット・変換下線は `TextBoxStyle` の別の設定です。

## hostの責務

1. フォントデータを読み込み、エンジンへ登録する。
2. 表示・編集用の文字サービスをDIへ登録する。
3. UIルートと必要な別SurfaceへサービスとContextを供給する。
4. Surfaceと入力接続の使用が終わってから、サービスとフォント資源を解放する。

`FontFamily` は登録名であり、ファイルパスではありません。テーマ定義を読んでもfont fileのロードは開始しません。登録とfallbackの設計はhost側の仕事です。

[DI登録の実例](../styling.md#文字サービスはuiホストが供給する) ／ [継承順序](scopes.md) ／ [文字描画](../../graphics/text-browser.md) ／ [編集](../text-editing.md)
