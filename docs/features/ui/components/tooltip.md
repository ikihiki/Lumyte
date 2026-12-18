# UI：ツールチップ（Tooltip）

操作のヒントを一時的に表示します。

## Playground

`isOpen` で補足を表示・非表示にできます。

## 基本の使い方

`Tooltip(popupHost: host, isOpen: show.Value, createPopup: CreateHelp)[anchor]` にメニュー用ホストと表示元を渡します。通常のポップアップとの違いは[ブラウザー例](../popup.md)でも比較できます。

[実装と検証手順](../menus.md)。

## バリエーションを試す

操作が必要な説明には [Popup](popup.md) を使います。補足だけの場合は Tooltip にし、ホストで起点にポインターを合わせてから外し、表示を閉じてもフォーカスが移らないことを確認します。

## 状態とイベント

表示条件は `isOpen` で渡し、`createPopup` で毎回新しいヒントを作ります。

## テーマ・スタイルのリファレンス

この部品自身に登録できる専用Styleプロパティはありません。

| 項目 | 対応・適用先 |
| --- | --- |
| テーマ経由の設定 | 本体専用のThemeKeyなし。 |
| 継承と適用範囲 | アンカー側の子は同一SurfaceのTheme／Styleを継承します。 |
| 個別指定・制限 | 別Surfaceの内容は `createPopup` と借用する `popupHost` が作成します。宣言的Popup／Dialogと異なる経路なので、独自hostではContext供給を明示的に実装します。吹き出しの背景・角丸のテーマキーはありません。 |

[テーマとStyleの解決順序](../styling/theme.md) ／ [文字設定の詳細](../styling/typography.md)

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `isOpen` | false | 表示要求 |
| `popupSize` | 240 × 80 | 表示寸法 |
| `popupHost` | null | 表示に必要なホスト |

## キーボードとアクセシビリティ

ホバーだけに頼らず、キーボードでフォーカスを当てた場合にも説明を提供します。

## 注意点

受動的なヒント内にはボタンや必須の入力を置かないでください。

## 関連項目

[Popup](popup.md) ／ [Menu](menu.md) ／ [使い方を組み合わせる](../menus.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Controls` の Tooltip 定義](../../../../src/UI/Lumyte.UI.Controls/Compose.Tooltip.cs)
