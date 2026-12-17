# UIテーマ：部品別対応リファレンス

テーマに値を入れられることと、各部品がその値を自動参照することは別です。この一覧は現行実装の対応範囲です。未対応のキーを暗黙に作ったり、CSSのように全プロパティへ適用したりはしません。

## 直接参照する部品

- [Button](../components/button.md)：`ButtonStyle.ThemeKey` と一部の `ThemeColors`。
- [Text](../components/text.md)・[TextBox](../components/text-box.md)・[NumericBox](../components/numeric-box.md)・[ImeCandidateView](../components/ime-candidate-view.md)：`Typography.Body` と `UiStyle.Text`。

## 全部品の対応

| 部品 | テーマ経由の設定 | 個別指定・適用範囲 |
| --- | --- | --- |
| [BusyIndicator](../components/busy-indicator.md) | 専用ThemeKeyなし。 | 円弧の色は `color` の直接引数です。`theme.Colors.Primary` を渡して共通配色にできます。 |
| [Button](../components/button.md) | あり：`ButtonStyle.ThemeKey`。 | `Button(style: ...)` が最優先です。`variant`・`size` は直接引数です。`Button.Background()[...]` を明示すると標準の背景・枠を置き換えます。子Textの文字設定は別に継承され、文字色が `OnPrimary` に自動変更されるわけではありません。 |
| [ChartLegend](../components/chart-legend.md) | チャート専用のThemeKeyなし。 | 系列の色・名前、`labels`、`showLines`・`showMarkers`を直接指定します。共通配色は、系列作成時などにテーマの色値を明示的に渡します。 |
| [ChartScale](../components/chart-scale.md) | チャート専用のThemeKeyなし。 | `axes: ChartAxes` と配置するPlotの設定を直接指定します。共通配色は、系列作成時などにテーマの色値を明示的に渡します。 |
| [CheckBox](../components/check-box.md) | 専用ThemeKeyなし。 | `foreground`・`trackColor`・`markSize`・`gap` は直接引数です。Backgroundスロットで装飾し、子Textの文字設定はその子が継承します。ButtonStyleの登録では本体の色は変わりません。 |
| [ComboBox](../components/combo-box.md) | 一覧本体の専用ThemeKeyなし。 | `selectedItemTemplate`・`emptyTemplate` および候補側の行にText・Button等を配置し、それぞれのテーマ対応を使います。仮想化の有無でテーマキーが増えることはありません。別Surfaceの候補表示はpopup host側のContext供給も確認してください。 |
| [DataGrid](../components/data-grid.md) | 一覧本体の専用ThemeKeyなし。 | 列設定のセル・ヘッダーの宣言にText・Button等を配置し、それぞれのテーマ対応を使います。仮想化の有無でテーマキーが増えることはありません。別Surfaceの候補表示はpopup host側のContext供給も確認してください。 |
| [Dialog](../components/dialog.md) | ホスト環境と内容のTheme／Styleを継承。 | 本体専用の背景色・角丸ThemeKeyはありません。内容側のText・Buttonが設定を参照し、子の局所Styleを重ねられます。`presentation` やモーダル等の挙動はテーマとは独立です。開いている内容の動的更新は、通常の宣言更新経路で行います。 |
| [DialogContent](../components/dialog-content.md) | 枠組み本体の専用ThemeKeyなし。 | Header・Content・Actions・Closeの宣言で外観を指定します。そこに配置した標準ButtonはButtonStyle、Textは文字設定をそれぞれ参照します。 |
| [Expander](../components/expander.md) | 枠組み本体の専用ThemeKeyなし。 | Header・Contentの宣言で外観を指定します。そこに配置した標準ButtonはButtonStyle、Textは文字設定をそれぞれ参照します。 |
| [Flex](../components/flex.md) | 本体専用のThemeKeyなし。 | 余白・枠・配置は `with` とレイアウト引数、背景は子Rectangle等で明示します。Themeスコープを置いてもレイアウト値は自動変更されません。 |
| [Grid](../components/grid.md) | 本体専用のThemeKeyなし。 | 余白・枠・配置は `with` とレイアウト引数、背景は子Rectangle等で明示します。Themeスコープを置いてもレイアウト値は自動変更されません。 |
| [Icon](../components/icon.md) | 専用ThemeKeyなし。 | 色・形は `IconSource` 側で定義します。glyph sourceは準備済みの文字描画であり、`Typography.Body` や `Style.Text` による再整形は行いません。 |
| [Image](../components/image.md) | 専用ThemeKeyなし。 | `source`・`stretch`・寸法を直接指定します。テーマ別画像が必要なら、使用する画像sourceをアプリ側で切り替えます。 |
| [ImeCandidateView](../components/ime-candidate-view.md) | 候補文字の設定のみ。 | 候補の配色・余白は直接引数 `style: ImeCandidateStyle` です。`Background`・`Foreground`・`SelectedBackground`・`SelectedForeground`・`Padding`・`RowSpacing` を指定できますが、これは `UiStyle` やテーマ登録ではありません。 |
| [ItemsRepeater](../components/items-repeater.md) | 一覧本体の専用ThemeKeyなし。 | `itemTemplate` で生成する各行にText・Button等を配置し、それぞれのテーマ対応を使います。仮想化の有無でテーマキーが増えることはありません。別Surfaceの候補表示はpopup host側のContext供給も確認してください。 |
| [LineChart](../components/line-chart.md) | チャート専用のThemeKeyなし。 | 系列の `ChartSeries.Color`、`strokeWidth`、`axes`・`legend`・`inspection` の各設定を直接指定します。共通配色は、系列作成時などにテーマの色値を明示的に渡します。 |
| [LinePlot](../components/line-plot.md) | チャート専用のThemeKeyなし。 | 系列の `ChartSeries.Color` と `strokeWidth`を直接指定します。共通配色は、系列作成時などにテーマの色値を明示的に渡します。 |
| [ListBox](../components/list-box.md) | 一覧本体の専用ThemeKeyなし。 | 継承する `itemTemplate` で生成する行にText・Button等を配置し、それぞれのテーマ対応を使います。仮想化の有無でテーマキーが増えることはありません。別Surfaceの候補表示はpopup host側のContext供給も確認してください。 |
| [Menu](../components/menu.md) | 枠組み本体の専用ThemeKeyなし。 | 各MenuItemの宣言で外観を指定します。そこに配置した標準ButtonはButtonStyle、Textは文字設定をそれぞれ参照します。 |
| [MenuItem](../components/menu-item.md) | 専用ThemeKeyなし。 | チェック等の色は `foreground` を直接指定します。ラベル用の子Textは文字設定を継承します。サブメニューの別Surfaceは借用するpopup hostのContext供給にも依存します。 |
| [NumericBox](../components/numeric-box.md) | TextBoxと同じ文字設定。 | `NumericBox.Background()[...]` と `with` は個別指定です。数値の範囲・刻みではなくフォント設定を変更する場合は `Style` を使います。NumericBox専用の配色ThemeKeyはありません。 |
| [Panel](../components/panel.md) | 本体専用のThemeKeyなし。 | 余白・枠・配置は `with` とレイアウト引数、背景は子Rectangle等で明示します。Themeスコープを置いてもレイアウト値は自動変更されません。 |
| [Popup](../components/popup.md) | ホスト環境と内容のTheme／Styleを継承。 | 本体専用の背景色・角丸ThemeKeyはありません。内容側のText・Buttonが設定を参照し、子の局所Styleを重ねられます。`presentation` やモーダル等の挙動はテーマとは独立です。開いている内容の動的更新は、通常の宣言更新経路で行います。 |
| [ProgressBar](../components/progress-bar.md) | 専用ThemeKeyなし。 | `foreground` と `background` を直接指定します。Track／Fillのスロットで構造を変える場合も、配置した宣言側で色を指定します。 |
| [RadioButton](../components/radio-button.md) | 専用ThemeKeyなし。 | `foreground`・`trackColor`・`markSize`・`gap` は直接引数です。Backgroundスロットで装飾し、子Textの文字設定はその子が継承します。ButtonStyleの登録では本体の色は変わりません。 |
| [RadioGroup](../components/radio-group.md) | 枠組み本体の専用ThemeKeyなし。 | 各RadioButtonとBackgroundの宣言で外観を指定します。そこに配置した標準ButtonはButtonStyle、Textは文字設定をそれぞれ参照します。 |
| [RangeSlider](../components/range-slider.md) | 専用ThemeKeyなし。 | `trackColor` と `thumbColor` が直接の配色指定です。二つのつまみを含め、ButtonStyleの登録では変更されません。 |
| [Rectangle](../components/rectangle.md) | 専用ThemeKeyなし。 | 塗りは `fill` の直接引数です。`Rectangle(fill: theme.Colors.Surface)` のように指定します。Themeスコープだけでは塗り色は変わりません。 |
| [ScatterChart](../components/scatter-chart.md) | チャート専用のThemeKeyなし。 | 系列の `ChartSeries.Color`、`markerSize`、`axes`・`legend`・`inspection` の各設定を直接指定します。共通配色は、系列作成時などにテーマの色値を明示的に渡します。 |
| [ScatterPlot](../components/scatter-plot.md) | チャート専用のThemeKeyなし。 | 系列の `ChartSeries.Color` と `markerSize`を直接指定します。共通配色は、系列作成時などにテーマの色値を明示的に渡します。 |
| [ScrollBar](../components/scroll-bar.md) | 専用ThemeKeyなし。 | `trackColor`・`thumbColor`・`minimumThumbSize` を直接指定します。テーマ切り替えに連動させる場合も、新しい値を引数へ渡して再構築します。 |
| [ScrollView](../components/scroll-view.md) | 本体専用のThemeKeyなし。 | 余白・枠・配置は `with` とレイアウト引数、背景は子Rectangle等で明示します。Themeスコープを置いてもレイアウト値は自動変更されません。 |
| [Separator](../components/separator.md) | 専用ThemeKeyなし。 | `color` と `thickness` を直接指定します。共通の枠色を使う場合は `theme.Colors.Outline` を明示的に渡します。 |
| [SizedBox](../components/sized-box.md) | 本体専用のThemeKeyなし。 | 余白・枠・配置は `with` とレイアウト引数、背景は子Rectangle等で明示します。Themeスコープを置いてもレイアウト値は自動変更されません。 |
| [Slider](../components/slider.md) | 専用ThemeKeyなし。 | `trackColor` と `thumbColor` を直接指定します。共通パレットを使う場合は `theme.Colors.Primary` などの値を引数へ渡します。 |
| [Stack](../components/stack.md) | 本体専用のThemeKeyなし。 | 余白・枠・配置は `with` とレイアウト引数、背景は子Rectangle等で明示します。Themeスコープを置いてもレイアウト値は自動変更されません。 |
| [Switch](../components/switch.md) | 専用ThemeKeyなし。 | `foreground`・`trackColor`・`markSize`・`gap` は直接引数です。Backgroundスロットで装飾し、子Textの文字設定はその子が継承します。ButtonStyleの登録では本体の色は変わりません。 |
| [TabItem](../components/tab-item.md) | 枠組み本体の専用ThemeKeyなし。 | Header・Contentの宣言で外観を指定します。そこに配置した標準ButtonはButtonStyle、Textは文字設定をそれぞれ参照します。 |
| [TabView](../components/tab-view.md) | 枠組み本体の専用ThemeKeyなし。 | 各TabItemのHeader・Contentの宣言で外観を指定します。そこに配置した標準ButtonはButtonStyle、Textは文字設定をそれぞれ参照します。 |
| [Text](../components/text.md) | 文字設定のみ。 | 文字色は `TextStyle` に含まれません。ホストの文字サービスが生成する描画の色を使い、`Colors.OnSurface` で自動着色しません。 |
| [TextBox](../components/text-box.md) | 文字設定のみ。 | 背景は `TextBox.Background()[...]`、余白・枠は `with` で指定します。文字・選択範囲・カーソル用の配色を一括登録する専用ThemeKeyはありません。文字設定だけの変更では、同じ編集Elementのfocus・文書・変換状態を維持します。 |
| [Toast](../components/toast.md) | 枠組み本体の専用ThemeKeyなし。 | Header・Content・Actions・Dismissの宣言で外観を指定します。そこに配置した標準ButtonはButtonStyle、Textは文字設定をそれぞれ参照します。 |
| [ToastHost](../components/toast-host.md) | 枠組み本体の専用ThemeKeyなし。 | 各Toastと通常の子の宣言で外観を指定します。そこに配置した標準ButtonはButtonStyle、Textは文字設定をそれぞれ参照します。 |
| [ToggleButton](../components/toggle-button.md) | 専用ThemeKeyなし。 | `foreground`・`trackColor`・`markSize`・`gap` は直接引数です。Backgroundスロットで装飾し、子Textの文字設定はその子が継承します。ButtonStyleの登録では本体の色は変わりません。 |
| [Tooltip](../components/tooltip.md) | 本体専用のThemeKeyなし。 | 別Surfaceの内容は `createPopup` と借用する `popupHost` が作成します。宣言的Popup／Dialogと異なる経路なので、独自hostではContext供給を明示的に実装します。吹き出しの背景・角丸のテーマキーはありません。 |
| [TreeView](../components/tree-view.md) | 一覧本体の専用ThemeKeyなし。 | `itemTemplate` で生成するノードの内容にText・Button等を配置し、それぞれのテーマ対応を使います。仮想化の有無でテーマキーが増えることはありません。別Surfaceの候補表示はpopup host側のContext供給も確認してください。 |
| [WebView](../components/web-view.md) | Lumyte側の専用ThemeKeyなし。 | ページの配色はWeb側で定義します。アプリのテーマと同期する場合は、WebViewのメッセージ経路などで必要な値をページへ渡す設計にします。 |
| [Wrap](../components/wrap.md) | 本体専用のThemeKeyなし。 | 余白・枠・配置は `with` とレイアウト引数、背景は子Rectangle等で明示します。Themeスコープを置いてもレイアウト値は自動変更されません。 |

## 同じ「style」という名前でも異なるもの

- `UiStyle` は部分木へ渡す一般の値です。文字と型付き部品登録を持ちます。
- `ButtonStyle` は標準Button用の部分上書き値です。テーマ登録と直接引数の両方で使えます。
- `ImeCandidateStyle` は候補表示の直接引数です。ThemeKeyへ自動登録されません。
- `with` は配置・余白・枠の幾何指定です。ThemeやStyleの伝播とは別です。

[テーマの定義](theme.md) ／ [継承の規則](scopes.md) ／ [Buttonの詳細](button.md) ／ [ガイド入口](../styling.md)
