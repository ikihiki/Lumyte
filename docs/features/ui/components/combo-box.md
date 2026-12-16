# UI：コンボボックス（ComboBox）

普段は選択結果だけを表示し、必要なときだけ候補を開きます。

## 基本の使い方

`ComboBox<string>` に `items`、`keySelector`、`popupHost` を指定し、`Item`、`SelectedItem`、`Empty` の表示を分けます。候補を常に出す構成は [ListBox](list-box.md) で試せます。

[実装と検証手順](../collections.md)。

## バリエーションを試す

[一覧から選ぶ例](list-box.md)では、候補を選ぶと選択先が変わります。同じ項目を ComboBox にするときは、選択キーを保持したまま候補の表示だけを閉じるようにします。ポップアップを開くにはホストが必要です。

## 状態とイベント

`onSelectionChanged` をモデルに戻し、`selectedKey` に同じキーを渡します。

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
