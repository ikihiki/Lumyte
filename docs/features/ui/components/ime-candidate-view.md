# UI：IME候補（ImeCandidateView）

文字の変換候補を一覧で表示します。

## Playground

`width` で候補一覧の幅を変えられます。

見本の候補は `first`、`second`、`third` で変更できます。OS の IME は起動しません。

## 基本の使い方

`ImeCandidateView(candidates: snapshot)` に入力セッションから届いた情報を渡します。

[実装と検証手順](../text-editing.md)。

## バリエーションを試す

[文字入力の実装](../text-editing.md)でアプリ内に候補を出す場合と、OS に表示を任せる場合を比べます。前者では候補を選ぶ間だけ一覧を出し、確定・キャンセル時に閉じます。実際の変換には IME を使える環境が必要です。

## 状態とイベント

次の候補スナップショットが届いたら置き換え、変換終了後は表示を外します。

## テーマ・スタイルのリファレンス

`ImeCandidateStyle.ThemeKey` をThemeまたはUiStyleへ登録できます。nullのプロパティは継承し、部品の `style:` が最後に重なります。

| プロパティ | 型・制約 | 既定値 |
| --- | --- | --- |
| `Background` | `SRgba<float>?`、各成分0〜1 | `Colors.Surface` |
| `Foreground` | `SRgba<float>?`、各成分0〜1 | `Colors.OnSurface` |
| `SelectedBackground` | `SRgba<float>?`、各成分0〜1 | `Colors.Primary` |
| `SelectedForeground` | `SRgba<float>?`、各成分0〜1 | `Colors.OnPrimary` |
| `Padding` | `float?`、有限・0以上 | `6` |
| `RowSpacing` | `float?`、有限・0以上 | `2` |

候補と選択候補の描画色・行の余白に適用します。文字の形・大きさはTypographyとUiStyle.Textを継承します。

状態色は無効→pressed→hover→通常の順で選びます。該当する状態プロパティのない部品には、その状態色はありません。

[テーマの定義と優先順位](../styling/theme.md) ／ [部品別対応一覧](../styling/reference.md)

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `candidates` | null | 候補のスナップショット |

## キーボードとアクセシビリティ

候補を操作するキーをアプリのショートカットと競合させないようにします。

## 注意点

OS 側の候補ウィンドウとの二重表示に注意します。実際の変換は Windows 上で確認します。

## 関連項目

[TextBox](text-box.md) ／ [Popup](popup.md) ／ [使い方を組み合わせる](../text-editing.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.TextEditing` の ImeCandidateView 定義](../../../../src/UI/Lumyte.UI.TextEditing/Compose.ImeCandidateView.cs)
