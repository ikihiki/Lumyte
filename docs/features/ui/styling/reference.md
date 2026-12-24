# UIテーマ：部品別対応リファレンス

テーマに値を入れられることと、各部品がその値を自動参照することは別です。この一覧は現行実装の対応範囲です。未対応のキーを暗黙に作ったり、CSSのように全プロパティへ適用したりはしません。

## 直接参照する部品

- Buttonと下表の操作・編集・一覧部品：型付きの部品StyleとThemeColors。
- [Text](../components/text.md)・[TextBox](../components/text-box.md)・[NumericBox](../components/numeric-box.md)・[ImeCandidateView](../components/ime-candidate-view.md)：`Typography.Body` と `UiStyle.Text`。

## 全部品の対応

| 部品 | テーマ経由の設定 | 個別指定・適用範囲 |
| --- | --- | --- |
| [BusyIndicator](../components/busy-indicator.md) | `BusyIndicatorStyle.ThemeKey` | 円弧の色を設定します。進捗や動作状態はテーマ対象ではありません。 全プロパティは部品ページを参照。 |
| [Button](../components/button.md) | あり：`ButtonStyle.ThemeKey`。 | `Button(style: ...)` が最優先です。`variant`・`size` は直接引数です。`Button.Background()[...]` を明示すると標準の背景・枠を置き換えます。子Textの文字設定は別に継承され、文字色が `OnPrimary` に自動変更されるわけではありません。 |
| [ChartLegend](../components/chart-legend.md) | チャート専用のThemeKeyなし。 | 系列の色・名前、`labels`、`showLines`・`showMarkers`を直接指定します。共通配色は、系列作成時などにテーマの色値を明示的に渡します。 |
| [ChartScale](../components/chart-scale.md) | チャート専用のThemeKeyなし。 | `axes: ChartAxes` と配置するPlotの設定を直接指定します。共通配色は、系列作成時などにテーマの色値を明示的に渡します。 |
| [CheckBox](../components/check-box.md) | `CheckBoxStyle.ThemeKey` | Backgroundスロットは背面に描画します。マークの標準描画は残り、子Textの文字色とは別設定です。 全プロパティは部品ページを参照。 |
| [ComboBox](../components/combo-box.md) | `ComboBoxStyle.ThemeKey` | 閉じた選択表示の背景に適用します。selectedItemTemplate／emptyTemplateはその上に描画されます。候補の別Surfaceへはpopup hostがTheme／Styleを供給する必要があります。 全プロパティは部品ページを参照。 |
| [DataGrid](../components/data-grid.md) | `DataGridStyle.ThemeKey` | ヘッダーとセルの標準背景へ適用します。利用者テンプレートはその上に描画され、独自の不透明背景があれば標準背景を覆います。列幅・行高・ソートはテーマとは独立です。 全プロパティは部品ページを参照。 |
| [Dialog](../components/dialog.md) | ホスト環境と内容のTheme／Styleを継承。 | 本体専用の背景色・角丸ThemeKeyはありません。内容側のText・Buttonが設定を参照し、子の局所Styleを重ねられます。`presentation` やモーダル等の挙動はテーマとは独立です。開いている内容の動的更新は、通常の宣言更新経路で行います。 |
| [DialogContent](../components/dialog-content.md) | `ControlSurfaceStyle.DialogContentKey` | 背景・枠・角丸をTheme／Style／直接のstyle引数で設定します。既存の内容スロットはその上に描画します。Expander／TabItemはヘッダー領域だけを描画し、子の入力と内容の配置は変更しません。 |
| [Expander](../components/expander.md) | `ControlSurfaceStyle.ExpanderKey` | 背景・枠・角丸をTheme／Style／直接のstyle引数で設定します。既存の内容スロットはその上に描画します。Expander／TabItemはヘッダー領域だけを描画し、子の入力と内容の配置は変更しません。 |
| [Flex](../components/flex.md) | 本体専用のThemeKeyなし。 | 余白・枠・配置は `with` とレイアウト引数、背景は子Rectangle等で明示します。Themeスコープを置いてもレイアウト値は自動変更されません。 |
| [Grid](../components/grid.md) | 本体専用のThemeKeyなし。 | 余白・枠・配置は `with` とレイアウト引数、背景は子Rectangle等で明示します。Themeスコープを置いてもレイアウト値は自動変更されません。 |
| [Icon](../components/icon.md) | 専用ThemeKeyなし。 | 色・形は `IconSource` 側で定義します。glyph sourceは準備済みの文字描画であり、`Typography.Body` や `Style.Text` による再整形は行いません。 |
| [Image](../components/image.md) | 専用ThemeKeyなし。 | `source`・`stretch`・寸法を直接指定します。テーマ別画像が必要なら、使用する画像sourceをアプリ側で切り替えます。 |
| [ImeCandidateView](../components/ime-candidate-view.md) | `ImeCandidateStyle.ThemeKey` | 候補と選択候補の描画色・行の余白に適用します。文字の形・大きさはTypographyとUiStyle.Textを継承します。 全プロパティは部品ページを参照。 |
| [ItemsRepeater](../components/items-repeater.md) | 一覧本体の専用ThemeKeyなし。 | `itemTemplate` で生成する各行にText・Button等を配置し、それぞれのテーマ対応を使います。仮想化の有無でテーマキーが増えることはありません。別Surfaceの候補表示はpopup host側のContext供給も確認してください。 |
| [LineChart](../components/line-chart.md) | チャート専用のThemeKeyなし。 | 系列の `ChartSeries.Color`、`strokeWidth`、`axes`・`legend`・`inspection` の各設定を直接指定します。共通配色は、系列作成時などにテーマの色値を明示的に渡します。 |
| [LinePlot](../components/line-plot.md) | チャート専用のThemeKeyなし。 | 系列の `ChartSeries.Color` と `strokeWidth`を直接指定します。共通配色は、系列作成時などにテーマの色値を明示的に渡します。 |
| [ListBox](../components/list-box.md) | `CollectionItemStyle.ThemeKey` | 標準項目背景と展開記号。利用者テンプレートは別です。 |
| [Menu](../components/menu.md) | `ControlSurfaceStyle.MenuKey` | 背景・枠・角丸をTheme／Style／直接のstyle引数で設定します。既存の内容スロットはその上に描画します。Expander／TabItemはヘッダー領域だけを描画し、子の入力と内容の配置は変更しません。 |
| [MenuItem](../components/menu-item.md) | `MenuItemStyle.ThemeKey` | チェック・サブメニュー記号に適用します。ラベルのTextはTypographyとUiStyle.Textを継承します。 全プロパティは部品ページを参照。 |
| [NumericBox](../components/numeric-box.md) | `TextBoxStyle.ThemeKey`と文字設定 | TextBoxと同じ通常・無効背景、通常・フォーカス枠、角丸、選択背景・キャレット・変換下線。 |
| [Panel](../components/panel.md) | 本体専用のThemeKeyなし。 | 余白・枠・配置は `with` とレイアウト引数、背景は子Rectangle等で明示します。Themeスコープを置いてもレイアウト値は自動変更されません。 |
| [Popup](../components/popup.md) | ホスト環境と内容のTheme／Styleを継承。 | 本体専用の背景色・角丸ThemeKeyはありません。内容側のText・Buttonが設定を参照し、子の局所Styleを重ねられます。`presentation` やモーダル等の挙動はテーマとは独立です。開いている内容の動的更新は、通常の宣言更新経路で行います。 |
| [ProgressBar](../components/progress-bar.md) | `ProgressBarStyle.ThemeKey` | Track／Fillスロットを明示した部分は標準描画を置き換えます。Valueはテーマでは変更しません。 全プロパティは部品ページを参照。 |
| [RadioButton](../components/radio-button.md) | `RadioButtonStyle.ThemeKey` | RadioGroupの選択状態でSelectedTrackColorを選びます。子Textの文字設定とは独立です。 全プロパティは部品ページを参照。 |
| [RadioGroup](../components/radio-group.md) | 枠組み本体の専用ThemeKeyなし。 | 各RadioButtonとBackgroundの宣言で外観を指定します。そこに配置した標準ButtonはButtonStyle、Textは文字設定をそれぞれ参照します。 |
| [RangeSlider](../components/range-slider.md) | `RangeSliderStyle.ThemeKey` | Track／Thumbテンプレートを指定した部分は利用者の描画が優先されます。二つのつまみが同じStyleを参照します。 全プロパティは部品ページを参照。 |
| [Rectangle](../components/rectangle.md) | 専用ThemeKeyなし。 | 塗りは `fill` の直接引数です。`Rectangle(fill: theme.Colors.Surface)` のように指定します。Themeスコープだけでは塗り色は変わりません。 |
| [ScatterChart](../components/scatter-chart.md) | チャート専用のThemeKeyなし。 | 系列の `ChartSeries.Color`、`markerSize`、`axes`・`legend`・`inspection` の各設定を直接指定します。共通配色は、系列作成時などにテーマの色値を明示的に渡します。 |
| [ScatterPlot](../components/scatter-plot.md) | チャート専用のThemeKeyなし。 | 系列の `ChartSeries.Color` と `markerSize`を直接指定します。共通配色は、系列作成時などにテーマの色値を明示的に渡します。 |
| [ScrollBar](../components/scroll-bar.md) | `ScrollBarStyle.ThemeKey` | MinimumThumbSizeはつまみの最小長です。スクロール範囲や現在位置はControllerが所有します。 全プロパティは部品ページを参照。 |
| [ScrollView](../components/scroll-view.md) | 本体専用のThemeKeyなし。 | 余白・枠・配置は `with` とレイアウト引数、背景は子Rectangle等で明示します。Themeスコープを置いてもレイアウト値は自動変更されません。 |
| [Separator](../components/separator.md) | 専用ThemeKeyなし。 | `color` と `thickness` を直接指定します。共通の枠色を使う場合は `theme.Colors.Outline` を明示的に渡します。 |
| [SizedBox](../components/sized-box.md) | 本体専用のThemeKeyなし。 | 余白・枠・配置は `with` とレイアウト引数、背景は子Rectangle等で明示します。Themeスコープを置いてもレイアウト値は自動変更されません。 |
| [Slider](../components/slider.md) | `SliderStyle.ThemeKey` | Track／Thumbテンプレートを指定した部分は利用者の描画が優先されます。値の範囲・刻み・向きはテーマ対象ではありません。 全プロパティは部品ページを参照。 |
| [Stack](../components/stack.md) | 本体専用のThemeKeyなし。 | 余白・枠・配置は `with` とレイアウト引数、背景は子Rectangle等で明示します。Themeスコープを置いてもレイアウト値は自動変更されません。 |
| [Switch](../components/switch.md) | `SwitchStyle.ThemeKey` | IsOnでSelectedTrackColorを選びます。子Textの文字設定とは独立です。 全プロパティは部品ページを参照。 |
| [TabItem](../components/tab-item.md) | `ControlSurfaceStyle.TabItemKey` | 背景・枠・角丸をTheme／Style／直接のstyle引数で設定します。既存の内容スロットはその上に描画します。Expander／TabItemはヘッダー領域だけを描画し、子の入力と内容の配置は変更しません。 |
| [TabView](../components/tab-view.md) | `ControlSurfaceStyle.TabViewKey` | 背景・枠・角丸をTheme／Style／直接のstyle引数で設定します。既存の内容スロットはその上に描画します。Expander／TabItemはヘッダー領域だけを描画し、子の入力と内容の配置は変更しません。 |
| [Text](../components/text.md) | Typography.Body・UiStyle.Text | ForegroundはColors.OnSurfaceを基底値とします。独自providerはTextStyleを反映してください。 |
| [TextBox](../components/text-box.md) | `TextBoxStyle.ThemeKey` | 入力欄系で通常・無効背景、通常・フォーカス枠、角丸、選択・キャレットを共有します。文字色・フォントはTypographyとUiStyle.Text、独自背景はBackgroundスロットで置換します。全プロパティは部品ページを参照。 |
| [Toast](../components/toast.md) | `ControlSurfaceStyle.ToastKey` | 背景・枠・角丸をTheme／Style／直接のstyle引数で設定します。既存の内容スロットはその上に描画します。Expander／TabItemはヘッダー領域だけを描画し、子の入力と内容の配置は変更しません。 |
| [ToastHost](../components/toast-host.md) | 枠組み本体の専用ThemeKeyなし。 | 各Toastと通常の子の宣言で外観を指定します。そこに配置した標準ButtonはButtonStyle、Textは文字設定をそれぞれ参照します。 |
| [ToggleButton](../components/toggle-button.md) | `ToggleButtonStyle.ThemeKey` | IsCheckedでSelectedTrackColorを選びます。子Textの文字設定とは独立です。 全プロパティは部品ページを参照。 |
| [Tooltip](../components/tooltip.md) | 本体専用のThemeKeyなし。 | 別Surfaceの内容は `createPopup` と借用する `popupHost` が作成します。宣言的Popup／Dialogと異なる経路なので、独自hostではContext供給を明示的に実装します。吹き出しの背景・角丸のテーマキーはありません。 |
| [TreeView](../components/tree-view.md) | `CollectionItemStyle.ThemeKey` | 標準項目背景と展開記号。利用者テンプレートは別です。 |
| [WebView](../components/web-view.md) | Lumyte側の専用ThemeKeyなし。 | ページの配色はWeb側で定義します。アプリのテーマと同期する場合は、WebViewのメッセージ経路などで必要な値をページへ渡す設計にします。 |
| [Wrap](../components/wrap.md) | 本体専用のThemeKeyなし。 | 余白・枠・配置は `with` とレイアウト引数、背景は子Rectangle等で明示します。Themeスコープを置いてもレイアウト値は自動変更されません。 |
| [TextArea](../components/text-area.md) | `TextBoxStyle.ThemeKey` と文字設定 | 通常・無効背景、通常・フォーカス枠、角丸、選択・キャレットを共通設定します。独自のBackgroundスロットは標準描画を置き換えます。 |
| [PasswordBox](../components/password-box.md) | `TextBoxStyle.ThemeKey` と文字設定 | 通常・無効背景、通常・フォーカス枠、角丸、選択・キャレットを共通設定します。独自のBackgroundスロットは標準描画を置き換えます。 |
| [DatePicker](../components/date-picker.md) | `TextBoxStyle.ThemeKey` と文字設定 | 通常・無効背景、通常・フォーカス枠、角丸、選択・キャレットを共通設定します。独自のBackgroundスロットは標準描画を置き換えます。 |
| [TimePicker](../components/time-picker.md) | `TextBoxStyle.ThemeKey` と文字設定 | 通常・無効背景、通常・フォーカス枠、角丸、選択・キャレットを共通設定します。独自のBackgroundスロットは標準描画を置き換えます。 |
| [Autocomplete](../components/autocomplete.md) | `TextBoxStyle.ThemeKey` と文字設定 | 通常・無効背景、通常・フォーカス枠、角丸、選択・キャレットを共通設定します。独自のBackgroundスロットは標準描画を置き換えます。 |
| [SplitView](../components/split-view.md) | 子のTheme／Styleを継承。専用ThemeKeyなし。 | 外観は内容スロットの標準部品・Text・明示的な装飾で指定します。配置や入力の意味をテーマで変更しません。 |
| [FormField](../components/form-field.md) | 子のTheme／Styleを継承。専用ThemeKeyなし。 | 外観は内容スロットの標準部品・Text・明示的な装飾で指定します。配置や入力の意味をテーマで変更しません。 |
| [ValidationMessage](../components/validation-message.md) | 子のTheme／Styleを継承。専用ThemeKeyなし。 | 外観は内容スロットの標準部品・Text・明示的な装飾で指定します。配置や入力の意味をテーマで変更しません。 |

## 組み合わせ部品とレシピ

| 部品 | テーマ経由の設定 | 個別指定・適用範囲 |
| --- | --- | --- |
| [ColorPicker](../components/color-picker.md) | 子Sliderの継承テーマ | `channelStyle` で行の外観を上書きする。プレビュー色は値そのもので、テーマによる変換はしない。 |
| [SearchBox](../components/search-box.md) | 子TextBox／Buttonと文字設定 | `editorStyle` は入力欄だけに適用する。ボタン内容は各関数が新しく生成する。 |
| [TagInput](../components/tag-input.md) | 子TextBox／Buttonと文字設定 | `editorStyle` は追加欄、`tagTemplate` はタグの本文を決める。 |
| [Breadcrumb](../components/breadcrumb.md) | 子Buttonと文字設定 | 経路内容は `itemTemplate` で渡す。専用のThemeKeyはない。 |
| [Pagination](../components/pagination.md) | 子Buttonと文字設定 | 現在位置はFilled、それ以外のページはText variant。ページ数はテーマで変えない。 |
| [Stepper](../components/stepper.md) | 子Buttonと文字設定 | 現在位置はFilled、それ以外はText variant。`stepTemplate` が状態に応じた本文を作る。 |
| [Toolbar／StatusBar](../recipes/toolbar-status.md) | 配置した子の既存テーマ | レシピは水平配置のみを指定し、専用のStyleを持たない。 |
| [Alert／MessageBanner](../recipes/persistent-messages.md) | 本文と操作Widgetの既存テーマ | 色線はseverityの固定色または `accent` で直接指定する。テーマの自動置換はしない。 |

## 同じ「style」という名前でも異なるもの

- `UiStyle` は部分木へ渡す一般の値です。文字と型付き部品登録を持ちます。
- `ButtonStyle` は標準Button用の部分上書き値です。テーマ登録と直接引数の両方で使えます。
- 各 `*Style` はテーマ登録・Styleスコープ・直接の `style:` 引数で同じ型を使います。CollectionItemStyleはListBox／TreeViewの内部項目へ継承します。
- `with` は配置・余白・枠の幾何指定です。ThemeやStyleの伝播とは別です。

[テーマの定義](theme.md) ／ [継承の規則](scopes.md) ／ [Buttonの詳細](button.md) ／ [ガイド入口](../styling.md)
