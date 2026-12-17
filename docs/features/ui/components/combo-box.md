# UI：コンボボックス（ComboBox）

候補を開いて一つの項目を選びます。

## Playground

`selectedKey` で表示する都市を選べます。

## 基本の使い方

`ComboBox<string>` に `items`、`keySelector`、`popupHost` を指定し、`Item`、`SelectedItem`、`Empty` の表示を分けます。候補を常に出す構成は [ListBox](../collections.md#example-try-list-box) で試せます。

[実装と検証手順](../collections.md)。

## バリエーションを試す

[一覧から選ぶ例](../collections.md#example-try-list-box)では、候補を選ぶと選択先が変わります。同じ項目を ComboBox にするときは、選択キーを保持したまま候補の表示だけを閉じるようにします。ポップアップを開くにはホストが必要です。

## 状態とイベント

`onSelectionChanged` をモデルに戻し、`selectedKey` に同じキーを渡します。

## テーマ・スタイルのリファレンス

- **テーマ経由の設定**：一覧本体の専用ThemeKeyなし。
- **継承と適用範囲**：選択色・罫線・背景を一括指定するテーマ登録はありません。
- **個別指定・制限**：`selectedItemTemplate`・`emptyTemplate` および候補側の行にText・Button等を配置し、それぞれのテーマ対応を使います。仮想化の有無でテーマキーが増えることはありません。別Surfaceの候補表示はpopup host側のContext供給も確認してください。

[テーマとStyleの基本](../styling.md) ／ [部品別対応一覧](../styling/reference.md) ／ [文字設定の全項目](../styling/typography.md)

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `popupHost` | null | 必須の候補表示ホスト |
| `popupSize` | 200 × 160 | 候補領域 |
| `height` | 32 | 閉じた状態の高さ |

## キーボードとアクセシビリティ

何を選ぶ欄なのかを未選択時にも示します。候補を閉じた後のフォーカスも確認します。

## 注意点

自由入力用ではありません。個別の UiSurface だけでは候補を開けません。

## 関連項目

[ListBox](list-box.md) ／ [TextBox](text-box.md) ／ [使い方を組み合わせる](../collections.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Collections` の ComboBox 定義](../../../../src/UI/Lumyte.UI.Collections/Compose.ComboBox.cs)
