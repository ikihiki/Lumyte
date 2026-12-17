# ADR-UI-0045: 入力文字列から候補を選ぶ

- 状態: 採用
- 日付: 2026-12-18
- 基準コミット: `9ff9b9c43`

## 背景

都市名などの有限候補を入力する画面では、文字列編集に加えて絞り込み、候補表示、確定と取消が必要になる。基準コードの TextBoxElement は編集を担当するが、候補 Popup の寿命は管理しない。利用側ごとに入力と Popup の取消処理を接続すると、閉じた候補からの遅延通知を処理してしまう危険がある。

## 決定

TextBoxElement の入力経路を再利用した専用宣言と実行要素を追加する。入力所有者を一つに保ち、既存の編集とIME処理を置き換えない。

### 利用者の変更前・変更後

変更前は TextBox の OnTextChanged を受けて利用側が候補を検索し、Popup を開いていた。変更後は検索と Popup 要求の所有者を AutocompleteElement にまとめる。以下は必要な依存を引数で受け取る最小例である。

```csharp
using System;
using Lumyte.UI;
using Lumyte.UI.Collections;
using Lumyte.UI.Media;
using Lumyte.UI.TextEditing;
using Widget = Lumyte.UI.Compose.Definitions.Widget;
using static Lumyte.UI.Collections.Compose;
using static Lumyte.UI.Media.Compose;

public static class AutocompleteUsage
{
    public static Widget Build(string query, ICollectionPopupHost host,
        IUiTextLayoutProvider inputLayout, ITextLayoutProvider itemLayout,
        Action<string> setQuery, Action<string> select)
        => Autocomplete(text: query, candidates: new[] { "Tokyo", "Kyoto" },
            layoutProvider: UiArgument<IUiTextLayoutProvider?>.Constant(inputLayout), popupHost: UiArgument<ICollectionPopupHost?>.Constant(host),
            itemTemplate: item => Text(value: item, layoutProvider: UiArgument<ITextLayoutProvider?>.Constant(itemLayout)),
            onTextChanged: change => setQuery(change.Text), onSelected: select);
}
```

`setQuery` の値を保存して次の query に戻す。select は候補確定時だけ呼ばれる。各レイアウトプロバイダーとホストの寿命は呼び出し側が持つ。

### 契約

候補は OrdinalIgnoreCase の部分一致で絞り、Ordinal の重複を除いて元の順序のまま件数制限する。候補リストは採用時にコピーし、採用後の外部変更を反映しない。空入力は全候補を検索し、一致がなければ Popup を開かない。上下矢印と Enter、候補のポインター操作を同じ確定処理へ渡す。Escape、宣言更新、所有者の破棄は借用 Popup の要求を解放する。世代番号で古い Popup からの確定を無視し、ホスト自体は破棄しない。候補確定は文字列変更通知を一度だけ行い、その後に選択通知を行う。通知中に所有者が破棄・置換された場合は後続通知を止める。

上の例で通知された値を次の宣言へ戻す責務は呼び出し側が持つ。読み取り専用ではキー選択もしない。候補の null、非正の件数、非正または非有限の Popup サイズは宣言検証で拒否する。

### API 差分

以下は追加する主要宣言の抜粋である。

```diff
namespace Lumyte.UI.Collections;
+ public partial class Compose.Definitions.Autocomplete : TextBox
+ {
+     public IReadOnlyList<string> Candidates { get; set; }
+     public int MaxSuggestions { get; set; } // 正数。既定20。
+     public ICollectionPopupHost? PopupHost { get; set; } // 必須。借用。
+     public Action<string>? OnSelected { get; set; }
+ }
```

## 検討した代替案

独立した入力要素は IME と編集バッファを重複所有するため採らない。Popup をグローバルサービスから取得する案は入力スコープと寿命を隠すため採らない。TextBox の入力所有者を継承し、ホストだけを明示的に借用する。

## 結果と影響

利用側の選択処理を減らし、コールバックで状態の所有権を明示する。自動テーマやグローバルサービスは追加しない。候補の全件を同期走査するため、大規模データの仮想検索、非同期取得、IME変換中の候補更新は対象外とする。

絞り込み、件数制限、キーとポインターの確定、取消と Popup の解放をテストで確認する。基準ソースは `9ff9b9c43:src/UI/Lumyte.UI.TextEditing/TextBoxElement.cs` の入力と変更通知である。
