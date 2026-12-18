# PasswordBox

`PasswordBox` はアプリが値を所有するテキスト編集部品である。宣言は受動的な Widget、実行時の状態は `PasswordBoxElement` が保持する。

## 利用例

```csharp
using Lumyte.Graphics.Text.Parley;
using Lumyte.UI.TextEditing;
using Lumyte.UI.TextEditing.Parley;

// engine はホストが生成・所有するフォント登録済みのエンジン。
static Compose.Definitions.PasswordBox CreateEditor(
    ParleyTextEngine2D engine, string value, Action<string> update)
{
    var provider = new ParleyUiTextLayoutProvider(engine);
    return UiEditorTextContext.Provide(provider, new Compose.Definitions.PasswordBox
    {
        Text = value,
        OnTextChanged = change => update(change.Text),
    });
}
```

通常のアプリではホストがフォントを継承環境へ提供する。上の低レベル例は `UiEditorTextContext.Provide` で明示的に提供する。書体とサイズは継承した `TextStyle` を使う。

ホストは既存の `UiTextInputConnection` を接続する。入力のたびに `OnTextChanged` が通知され、アプリは次の宣言へ値を戻す。キーを保った再構築では文書、選択、IME 組み立てを引き継ぐ。`IsReadOnly` は利用者による変更を禁止するが、アプリからの値更新は許可する。

## 動作と制約

`PasswordBoxElement.IsPassword` は常に `true` である。描画提供者には UTF-16 コード単位ごとの黒丸だけを渡す。コピーと切り取りは何もせず、貼り付けは通常どおり編集する。診断ホストの `ReadValue` は検査を許可したホストでも例外になる。

これは暗号化された保管庫ではない。`Text`、`Document`、明示的な変更通知と OS の入力セッションには平文の managed string が存在する。メモリ消去、ダンプからの保護、文字数の秘匿は保証しない。アプリはこれらをログへ書かず、不要な参照を保持しない。IME の候補表示は OS の責務であり、周囲からの覗き見防止は保証しない。

レイアウト提供者は借用であり、呼び出し側が寿命を管理する。レイアウト作成またはリビジョン検査が失敗した場合は以前のレイアウトを公開したまま例外を返す。提供者がない場合は描画しない。

## 主なプロパティと操作

- `Text` は制御値、`OnTextChanged` は確定値の変更通知。`OnCompositionChanged` は IME の組み立て通知。
- `UiEditorTextContext.Font` は描画・ヒットテストを担う継承サービス。`IsReadOnly` の既定値は `false`。
- 左右矢印、Home/End、Shift による選択、Backspace/Delete、Ctrl+A、貼り付けは既存の入力接続を利用する。
- 文書の既定上限は UTF-16 の 32768 コード単位。単独サロゲートは拒否する。公開プロパティに最大長変更機能はない。
- Enter による改行挿入とコピー・切り取りは無効。改行を含む値は単一行へ正規化する。表示切り替え（reveal）機能は提供しない。

## 関連

[秘密値編集の ADR](../../../adr/ui/UI-0044-password-editor.md)、
[TextArea](text-area.md)。
実装は `src/UI/Lumyte.UI.TextEditing/PasswordBoxElement.cs`、
入力制限は `src/UI/Lumyte.UI.Windowing.TextInput/UiTextInputConnection.cs`、
検証は `tests/UI/Lumyte.UI.TextEditing.Tests/Integration/PriorityEditorConnectionTests.cs`。
