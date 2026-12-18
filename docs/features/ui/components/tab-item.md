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

## テーマ・スタイルのリファレンス

この部品自身に登録できる専用Styleプロパティはありません。

| 項目 | 対応・適用先 |
| --- | --- |
| テーマ経由の設定 | 枠組み本体の専用ThemeKeyなし。 |
| 継承と適用範囲 | 同一Surface上の子が参照するTheme／Styleは継承されますが、本体の装飾を一括変更する登録はありません。 |
| 個別指定・制限 | Header・Contentの宣言で外観を指定します。そこに配置した標準ButtonはButtonStyle、Textは文字設定をそれぞれ参照します。 |

[テーマとStyleの解決順序](../styling/theme.md) ／ [文字設定の詳細](../styling/typography.md)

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
