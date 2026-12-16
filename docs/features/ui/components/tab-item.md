# UI：タブ項目（TabItem）

タブの見出しと内容を組にします。

## Playground

`label` で見本のタブ名を変えられます。

## 基本の使い方

`TabItem(key: "plan")[TabItem.Header()[title], TabItem.Content()[body]]` を TabView に追加します。

[TabView と一緒に試す](tab-view.md)。

## バリエーションを試す

[タブの例](tab-view.md)で左の「プラン」を押し、次に「アカウント」を押します。二つの見出しを残したまま、右の本文だけが入れ替わります。

## 状態とイベント

親の `selectedKey` がこの項目のキーになったときに本文が表示されます。

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `key` | 未指定 | 選択用の一意なキー |
| `isEnabled` | true | 選択の可否 |

## キーボードとアクセシビリティ

短く区別できる見出しを付けます。左右に並べる前提で案内しないでください。

## 注意点

本文を見出しスロットに入れないようにします。

## 関連項目

[TabView](tab-view.md) ／ [Expander](expander.md) ／ [使い方を組み合わせる](../tabs.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Controls` の TabItem 定義](../../../../src/UI/Lumyte.UI.Controls/Compose.TabItem.cs)
