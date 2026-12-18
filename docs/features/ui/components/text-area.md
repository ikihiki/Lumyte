# TextArea

`TextArea` はアプリが値を所有するテキスト編集部品である。宣言は受動的な Widget、実行時の状態は `TextAreaElement` が保持する。

## 利用例

```csharp
using Lumyte.Graphics.Text.Parley;
using Lumyte.UI.TextEditing;
using Lumyte.UI.TextEditing.Parley;

// engine はホストが生成・所有するフォント登録済みのエンジン。
static Compose.Definitions.TextArea CreateEditor(
    ParleyTextEngine2D engine, string value, Action<string> update)
{
    var provider = new ParleyUiTextLayoutProvider(engine);
    return UiEditorTextContext.Provide(provider, new Compose.Definitions.TextArea
    {
        Text = value,
        OnTextChanged = change => update(change.Text),
    });
}
```

通常のアプリではホストがフォントを継承環境へ提供する。上の低レベル例は `UiEditorTextContext.Provide` で明示的に提供する。書体とサイズは継承した `TextStyle` を使う。

ホストは既存の `UiTextInputConnection` を接続する。入力のたびに `OnTextChanged` が通知され、アプリは次の宣言へ値を戻す。キーを保った再構築では文書、選択、IME 組み立てを引き継ぐ。`IsReadOnly` は利用者による変更を禁止するが、アプリからの値更新は許可する。

## 動作と制約

`WrapText` の既定値は `true` で、配置幅をレイアウト提供者へ渡す。`false` は折り返さず横方向にスクロールする。Enter は改行を挿入し、上下矢印は表示行へ移動する。キャレットが見えるよう上下左右のオフセットを調整する。ホイールは表示範囲内でスクロールし、端では親へ操作を返す。

レイアウト提供者は借用であり、呼び出し側が寿命を管理する。レイアウト作成またはリビジョン検査が失敗した場合は以前のレイアウトを公開したまま例外を返す。提供者がない場合は描画しない。

## 主なプロパティと操作

- `Text` は制御値、`OnTextChanged` は確定値の変更通知。`OnCompositionChanged` は IME の組み立て通知。
- `UiEditorTextContext.Font` は描画・ヒットテストを担う継承サービス。`IsReadOnly` の既定値は `false`。
- 左右矢印、Home/End、Shift による選択、Backspace/Delete、Ctrl+A、貼り付けは既存の入力接続を利用する。
- 文書の既定上限は UTF-16 の 32768 コード単位。単独サロゲートは拒否する。公開プロパティに最大長変更機能はない。
- 改行は LF に正規化し、CRLF/CR 入力も保持する。折り返しは `WrapText` で切り替える。

## 関連

[複数行編集の ADR](../../../adr/ui/UI-0043-multiline-editor.md)、
[PasswordBox](password-box.md)。
実装は `src/UI/Lumyte.UI.TextEditing/TextAreaElement.cs` と
`src/Core/Lumyte.TextEditing/TextDocument.cs`、検証は
`tests/UI/Lumyte.UI.TextEditing.Tests/Cpu/PriorityEditorsTests.cs` と
`Integration/PriorityEditorConnectionTests.cs`。
