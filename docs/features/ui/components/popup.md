# UI：ポップアップ（Popup）

部品の近くに操作欄を開きます。

## Playground

`placement` で起点に対する表示位置を選べます。

見本では同じキャンバス内で配置を比較します。別ウィンドウを開くには実行ホストが必要です。

## 基本の使い方

[ブラウザーで実行](../../../../samples/Lumyte.Documentation.Runner/wwwroot/ui/browser/index.html?popups)し、青い領域を右クリックします。`Popup(key: "menu", anchor: "trigger", isOpen: open.Value)[body]` の anchor は起点のキーです。

[実装と検証手順](../popup.md)。

## バリエーションを試す

[ポップアップの操作](../popup.md)で開く位置と閉じる操作を試します。回答を得るまで他の操作を止めたい場合は、[ダイアログ](dialog.md)を選びます。

## 状態とイベント

`onDismiss` を受けてモデルの開閉状態も更新します。

## テーマ・スタイルのリファレンス

この部品自身に登録できる専用Styleプロパティはありません。

| 項目 | 対応・適用先 |
| --- | --- |
| テーマ経由の設定 | ホスト環境と内容のTheme／Styleを継承。 |
| 継承と適用範囲 | 独立した内容Surfaceの内部ルートへ、所有元のホスト文字サービス・テーマ・外側Styleを引き継いで作成します。 |
| 個別指定・制限 | 本体専用の背景色・角丸ThemeKeyはありません。内容側のText・Buttonが設定を参照し、子の局所Styleを重ねられます。`presentation` やモーダル等の挙動はテーマとは独立です。開いている内容の動的更新は、通常の宣言更新経路で行います。 |

[テーマとStyleの解決順序](../styling/theme.md) ／ [文字設定の詳細](../styling/typography.md)

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `anchor` | 必須 | 起点のキー |
| `isOpen` | false | 開く要求 |
| `onDismiss` | null | 閉じる要求の通知 |

## キーボードとアクセシビリティ

Esc や外側の操作を試し、閉じた後に元の部品から操作を再開できるか確認します。

## 注意点

独立した surface と入力経路が必要です。通常の Panel の重ね合わせとは異なります。

## 関連項目

[Dialog](dialog.md) ／ [Tooltip](tooltip.md) ／ [使い方を組み合わせる](../popup.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Windowing` の Popup 定義](../../../../src/UI/Lumyte.UI.Windowing/Compose.Popup.cs)
