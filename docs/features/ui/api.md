# UI：APIリファレンス

通常のアプリは集約 `Lumyte.UI` を参照し、`using static Lumyte.UI.Compose;` から標準部品を構築します。表に示すモジュールは宣言型と実装の所有先であり、利用側で全モジュールを静的 import する必要はありません。

部品名から引く C# の索引です。名前を選ぶと使い方と主な引数、定義を選ぶとビルド対象コミットの宣言を開きます。
`Compose.Definitions` は宣言、`Compose` はそれを作るファクトリーです。たとえば `IsEnabled` は名前付き引数 `isEnabled` に対応します。

地図を表示する [MapView](map-view.md) は標準部品とは別に [Lumyte.Maps.UI](../../../src/Maps/Lumyte.Maps.UI/MapView.cs) が提供します。`new MapView { Session = map }` で作成します。

## 共通の引数

| 引数 | 型 | 既定 | 用途 |
| --- | --- | --- | --- |
| `width` / `height` | `float?` | 未指定 | 論理単位の希望寸法 |
| `isVisible` | `bool` | true | 表示 |
| `isEnabled` | `bool` | true | 自分と子への入力 |
| `hitTestVisible` | `bool` | true | 入力とフォーカスの探索 |
| `focusable` | `bool` | 部品による | キー移動の対象 |
| `key` | `string?` | 未指定 | 同じ部品の識別 |
| `automationName` | `string?` | 未指定 | 操作対象の名前 |

入力と表示の可否は親の状態にも制限されます。共通 API の定義：[寸法](../../../src/UI/Lumyte.UI.Core/Widget.Layout.cs)・[入力](../../../src/UI/Lumyte.UI.Core/Widget.Input.cs)・[修飾](../../../src/UI/Lumyte.UI.Core/Compose.BoxModifiers.cs)・[Signal引数](../../../src/UI/Lumyte.UI.Core/UiArgument.cs)。

## 部品別の宣言

`using static` に指定する型は `Lumyte.UI` と下表の接尾辞をつないだものです。例：`using static Lumyte.UI.Controls.Compose;`

| 名前 | 接尾辞 | 主な引数・スロット | 定義 |
| --- | --- | --- | --- |
| [Autocomplete](components/autocomplete.md) | `.Collections.Compose` | `text`、`candidates`、`popupHost`、`itemTemplate`、`maxSuggestions`、`onSelected` | [宣言](../../../src/UI/Lumyte.UI.Collections/Compose.Autocomplete.cs) |
| [DatePicker](components/date-picker.md) | `.TextEditing.Compose` | `value`、`min`、`max`、`onChanged`、`onCommitted` | [宣言](../../../src/UI/Lumyte.UI.TextEditing/Compose.DatePicker.cs) |
| [TimePicker](components/time-picker.md) | `.TextEditing.Compose` | `value`、`min`、`max`、`onChanged`、`onCommitted` | [宣言](../../../src/UI/Lumyte.UI.TextEditing/Compose.TimePicker.cs) |
| [TextArea](components/text-area.md) | `.TextEditing.Compose` | `text`、`wrapText`、`onTextChanged`、`Background` | [宣言](../../../src/UI/Lumyte.UI.TextEditing/Compose.TextArea.cs) |
| [PasswordBox](components/password-box.md) | `.TextEditing.Compose` | `text`、`onTextChanged`、`Background` | [宣言](../../../src/UI/Lumyte.UI.TextEditing/Compose.PasswordBox.cs) |
| [FormField](components/form-field.md) | `.Controls.Compose` | `isInvalid`、`Label`、`Editor`、`Validation` | [宣言](../../../src/UI/Lumyte.UI.Controls/Compose.FormField.cs) |
| [ValidationMessage](components/validation-message.md) | `.Controls.Compose` | 通常の子として検証結果を表示 | [宣言](../../../src/UI/Lumyte.UI.Controls/Compose.FormField.cs) |
| [SplitView](components/split-view.md) | `.Compose` | `orientation`、`dividerThickness`、`smallStep`、`largeStep`、`onChanged`、`onCommitted`、`Pane` | [宣言](../../../src/UI/Lumyte.UI.Core/Compose.SplitView.cs) |
| [BusyIndicator](components/busy-indicator.md) | `.Media.Compose` | `color` | [宣言](../../../src/UI/Lumyte.UI.Media/Compose.BusyIndicator.cs) |
| [Button](components/button.md) | `.Compose` | `onClick`、`Background` | [宣言](../../../src/UI/Lumyte.UI.Controls/Compose.Button.cs) |
| [CheckBox](components/check-box.md) | `.Controls.Compose` | `isChecked`、`onChanged`、`threeState`、`markSize`、`gap` | [宣言](../../../src/UI/Lumyte.UI.Controls/Compose.CheckBox.cs) |
| [ComboBox](components/combo-box.md) | `.Collections.Compose` | `popupHost`、`selectedItemTemplate`、`emptyTemplate`、`popupSize`、`Item` | [宣言](../../../src/UI/Lumyte.UI.Collections/Compose.ComboBox.cs) |
| [DataGrid](components/data-grid.md) | `.Collections.Compose` | `items`、`keySelector`、`columns`、`selectedKey`、`onSelectionChanged` | [宣言](../../../src/UI/Lumyte.UI.Collections/Compose.DataGrid.cs) |
| [Dialog](components/dialog.md) | `.Windowing.Compose` | `title`、`isOpen`、`isModal`、`presentation`、`closeOnEscape` | [宣言](../../../src/UI/Lumyte.UI.Windowing/Compose.Dialog.cs) |
| [DialogContent](components/dialog-content.md) | `.Controls.Compose` | `closeName`、`Close`、`Header`、`Content`、`Actions` | [宣言](../../../src/UI/Lumyte.UI.Controls/Compose.DialogContent.cs) |
| [Expander](components/expander.md) | `.Controls.Compose` | `isExpanded`、`onChanged`、`Header`、`Content` | [宣言](../../../src/UI/Lumyte.UI.Controls/Compose.Expander.cs) |
| [Flex](components/flex.md) | `.Compose` | `mainAxisAlignment`、`crossAxisAlignment`、`orientation`、`spacing` | [宣言](../../../src/UI/Lumyte.UI.Core/Compose.Flex.cs) |
| [Grid](components/grid.md) | `.Compose` | `rows`、`columns`、`rowSpacing`、`columnSpacing` | [宣言](../../../src/UI/Lumyte.UI.Core/Compose.Grid.cs) |
| [Icon](components/icon.md) | `.Media.Compose` | `source`、`size` | [宣言](../../../src/UI/Lumyte.UI.Media/Compose.Icon.cs) |
| [Image](components/image.md) | `.Media.Compose` | `source`、`placeholderSize`、`stretch` | [宣言](../../../src/UI/Lumyte.UI.Media/Compose.Image.cs) |
| [ImeCandidateView](components/ime-candidate-view.md) | `.TextEditing.Compose` | `candidates`、`style`、`onAction` | [宣言](../../../src/UI/Lumyte.UI.TextEditing/Compose.ImeCandidateView.cs) |
| [ItemsRepeater](components/items-repeater.md) | `.Collections.Compose` | `items`、`keySelector`、`itemTemplate`、`orientation`、`Item` | [宣言](../../../src/UI/Lumyte.UI.Collections/Compose.ItemsRepeater.cs) |
| [LineChart](components/line-chart.md) | `.Charts.Compose` | `viewport`、`series`、`strokeWidth`、`axes`、`legend`、`inspection`、`navigation`、`onViewportChanged` | [宣言](../../../src/UI/Lumyte.UI.Charts/Compose.LineChart.cs) |
| [ScatterChart](components/scatter-chart.md) | `.Charts.Compose` | `viewport`、`series`、`markerSize`、`axes`、`legend`、`inspection`、`navigation`、`onViewportChanged` | [宣言](../../../src/UI/Lumyte.UI.Charts/Compose.ScatterChart.cs) |
| [ChartScale](components/chart-scale.md) | `.Charts.Compose` | `viewport`、`axes`、`[]`でPlotを重ねる | [宣言](../../../src/UI/Lumyte.UI.Charts/Compose.ChartScale.cs) |
| [LinePlot](components/line-plot.md) | `.Charts.Compose` | `series`、`strokeWidth` | [宣言](../../../src/UI/Lumyte.UI.Charts/Compose.LinePlot.cs) |
| [ScatterPlot](components/scatter-plot.md) | `.Charts.Compose` | `series`、`markerSize` | [宣言](../../../src/UI/Lumyte.UI.Charts/Compose.ScatterPlot.cs) |
| [ChartLegend](components/chart-legend.md) | `.Charts.Compose` | `series`、`labels`、`showLines`、`showMarkers` | [宣言](../../../src/UI/Lumyte.UI.Charts/Compose.ChartLegend.cs) |
| [ListBox](components/list-box.md) | `.Collections.Compose` | `selectedKey`、`onSelectionChanged`、`itemEnabled`、`itemVisible`、`virtualization` | [宣言](../../../src/UI/Lumyte.UI.Collections/Compose.ListBox.cs) |
| [Menu](components/menu.md) | `.Controls.Compose` | `popupHost` | [宣言](../../../src/UI/Lumyte.UI.Controls/Compose.Menu.cs) |
| [MenuItem](components/menu-item.md) | `.Controls.Compose` | `onInvoke`、`createSubmenu`、`isCheckable`、`isChecked`、`onChanged` | [宣言](../../../src/UI/Lumyte.UI.Controls/Compose.MenuItem.cs) |
| [NumericBox](components/numeric-box.md) | `.TextEditing.Compose` | `value`、`min`、`max`、`culture`、`onChanged` | [宣言](../../../src/UI/Lumyte.UI.TextEditing/Compose.NumericBox.cs) |
| [Panel](components/panel.md) | `.Compose` | 共通の引数 | [宣言](../../../src/UI/Lumyte.UI.Core/Compose.Panel.cs) |
| [Popup](components/popup.md) | `.Windowing.Compose` | `anchor`、`isOpen`、`placement`、`presentation`、`onDismiss` | [宣言](../../../src/UI/Lumyte.UI.Windowing/Compose.Popup.cs) |
| [ProgressBar](components/progress-bar.md) | `.Media.Compose` | `value`、`foreground`、`background`、`Track`、`Fill` | [宣言](../../../src/UI/Lumyte.UI.Media/Compose.ProgressBar.cs) |
| [RadioButton](components/radio-button.md) | `.Controls.Compose` | `markSize`、`gap`、`foreground`、`trackColor`、`Background` | [宣言](../../../src/UI/Lumyte.UI.Controls/Compose.RadioButton.cs) |
| [RadioGroup](components/radio-group.md) | `.Controls.Compose` | `selectedKey`、`onChanged`、`Background` | [宣言](../../../src/UI/Lumyte.UI.Controls/Compose.RadioGroup.cs) |
| [RangeSlider](components/range-slider.md) | `.Controls.Compose` | `min`、`max`、`step`、`orientation`、`isReversed` | [宣言](../../../src/UI/Lumyte.UI.Controls/Compose.RangeSlider.cs) |
| [Rectangle](components/rectangle.md) | `.Compose` | `fill` | [宣言](../../../src/UI/Lumyte.UI.Core/Compose.Rectangle.cs) |
| [ScrollBar](components/scroll-bar.md) | `.Controls.Compose` | `controller`、`orientation`、`minimumThumbSize`、`lineStep`、`thumbColor` | [宣言](../../../src/UI/Lumyte.UI.Controls/Compose.ScrollBar.cs) |
| [ScrollView](components/scroll-view.md) | `.Compose` | `controller`、`orientation` | [宣言](../../../src/UI/Lumyte.UI.Core/Compose.ScrollView.cs) |
| [Separator](components/separator.md) | `.Compose` | `orientation`、`thickness`、`color` | [宣言](../../../src/UI/Lumyte.UI.Core/Compose.Separator.cs) |
| [SizedBox](components/sized-box.md) | `.Compose` | 共通の引数 | [宣言](../../../src/UI/Lumyte.UI.Core/Compose.SizedBox.cs) |
| [Slider](components/slider.md) | `.Controls.Compose` | `min`、`max`、`step`、`orientation`、`isReversed` | [宣言](../../../src/UI/Lumyte.UI.Controls/Compose.Slider.cs) |
| [Stack](components/stack.md) | `.Compose` | `orientation`、`spacing` | [宣言](../../../src/UI/Lumyte.UI.Core/Compose.Stack.cs) |
| [Switch](components/switch.md) | `.Controls.Compose` | `isOn`、`onChanged`、`markSize`、`gap`、`foreground` | [宣言](../../../src/UI/Lumyte.UI.Controls/Compose.Switch.cs) |
| [TabItem](components/tab-item.md) | `.Controls.Compose` | `Header`、`Content` | [宣言](../../../src/UI/Lumyte.UI.Controls/Compose.TabItem.cs) |
| [TabView](components/tab-view.md) | `.Controls.Compose` | `selectedKey`、`onSelectionChanged`、`headerWidth`、`headerHeight` | [宣言](../../../src/UI/Lumyte.UI.Controls/Compose.TabView.cs) |
| [Text](components/text.md) | `.Media.Compose` | `value`、`layoutProvider` | [宣言](../../../src/UI/Lumyte.UI.Media/Compose.Text.cs) |
| [TextBox](components/text-box.md) | `.TextEditing.Compose` | `text`、`isReadOnly`、`onTextChanged`、`onCompositionChanged` | [宣言](../../../src/UI/Lumyte.UI.TextEditing/Compose.TextBox.cs) |
| [Toast](components/toast.md) | `.Controls.Compose` | `onDismissRequested`、`dismissName`、`Dismiss`、`Header`、`Content` | [宣言](../../../src/UI/Lumyte.UI.Controls/Compose.Toast.cs) |
| [ToastHost](components/toast-host.md) | `.Controls.Compose` | `controller` | [宣言](../../../src/UI/Lumyte.UI.Controls/Compose.ToastHost.cs) |
| [ToggleButton](components/toggle-button.md) | `.Controls.Compose` | `isChecked`、`onChanged`、`markSize`、`gap`、`foreground` | [宣言](../../../src/UI/Lumyte.UI.Controls/Compose.ToggleButton.cs) |
| [Tooltip](components/tooltip.md) | `.Controls.Compose` | `popupHost`、`isOpen`、`createPopup`、`popupSize` | [宣言](../../../src/UI/Lumyte.UI.Controls/Compose.Tooltip.cs) |
| [TreeView](components/tree-view.md) | `.Collections.Compose` | `roots`、`keySelector`、`childrenSelector`、`hasChildren`、`keyPathSelector` | [宣言](../../../src/UI/Lumyte.UI.Collections/Compose.TreeView.cs) |
| [WebView](components/web-view.md) | `.WebView.Compose` | `session`、`onWebMessageReceived` | [宣言](../../../src/UI/Lumyte.UI.WebView/Compose.WebView.cs) |
| [Wrap](components/wrap.md) | `.Compose` | `mainAxisAlignment`、`crossAxisAlignment`、`runAlignment`、`orientation`、`spacing` | [宣言](../../../src/UI/Lumyte.UI.Core/Compose.Wrap.cs) |

## イベントを選ぶ

- `onClick`：動作の要求。`Action` なので引数なし。[Button の入力定義](../../../src/UI/Lumyte.UI.Controls/Compose.Button.Input.cs)
- `onChanged`：変更後の値。Switch では `bool`、CheckBox は `bool?`、Slider は `double`。
- `onCommitted`：操作の完了。Slider では変更がない場合も届くため前回の値と区別します。
- `onSelectionChanged`：選択した項目のキー。選択がない場合も扱います。

[コンポーネントカタログ](components.md) ／ [Signal 入門](../signals/README.md) ／ [UI の内部契約](contracts.md)

## チャートのデータと設定

[チャートAPIリファレンス](charts/reference.md)で、Factoryの既定値と制約、
`ChartPoint`・`ChartSeries`・`ChartViewport`、`ChartAxes`・`ChartTicks`、
`ChartLegendOptions`・`ChartInspection`・`ChartSelection`をまとめて確認できます。

[ChartNavigationの使い方](charts/navigation.md) — zoom／pan／Touch pinchと、範囲の所有・共有・リセット。

## 色の選択

[ColorPicker](components/color-picker.md) はRGBA成分と透明度を編集する。

## 入力と手順の組み合わせ

[検索する（SearchBox）](components/search-box.md) ／ [複数のタグを入力する（TagInput）](components/tag-input.md) ／ [階層位置を示す（Breadcrumb）](components/breadcrumb.md) ／ [ページを切り替える（Pagination）](components/pagination.md) ／ [手順と進捗を示す（Stepper）](components/stepper.md)
