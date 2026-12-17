# Autocomplete

文字列を編集し、有限の候補から選ぶコントロール。入力と IME は TextBox、候補の表示とポインター操作は ListBox と借用 Popup ホストを使う。

## 使用例

次のメソッドは必要な依存を引数で受ける。`layoutProvider` は入力用、`itemLayoutProvider` は候補の Text 表示用で、異なるインターフェイスである。呼び出し側が両プロバイダーと `popupHost` の寿命を管理する。

```csharp
using System;
using Lumyte.UI;
using Lumyte.UI.Collections;
using Lumyte.UI.Media;
using Lumyte.UI.TextEditing;
using Widget = Lumyte.UI.Compose.Definitions.Widget;
using static Lumyte.UI.Collections.Compose;
using static Lumyte.UI.Media.Compose;

public static class CityInput
{
    public static Widget Build(
        string query,
        ICollectionPopupHost popupHost,
        IUiTextLayoutProvider layoutProvider,
        ITextLayoutProvider itemLayoutProvider,
        Action<string> setQuery,
        Action<string> selectCity)
    {
        return Autocomplete(
            width: 240, height: 32,
            text: query,
            candidates: new[] { "Tokyo", "Kyoto", "Osaka" },
            popupHost: UiArgument<ICollectionPopupHost?>.Constant(popupHost),
            layoutProvider: UiArgument<IUiTextLayoutProvider?>.Constant(layoutProvider),
            itemTemplate: name => Text(value: name, layoutProvider: UiArgument<ITextLayoutProvider?>.Constant(itemLayoutProvider)),
            maxSuggestions: 10,
            onTextChanged: change => setQuery(change.Text),
            onSelected: selectCity);
    }
}
```

`setQuery` で受けた文字列を保存し、次の宣言の `query` に戻す。`selectCity` は候補確定時の処理である。宣言更新は候補を閉じるため、再構築後は矢印キーまたは次の編集で再び開く。

## プロパティ

- `Text` は編集文字列。候補外の文字列も許可する。
- `Candidates` は必須の有限リスト。採用時にコピーするため、採用後の元配列の変更は反映しない。更新は新しい宣言で渡す。採用中の並行変更はしない。null リストと null 要素は拒否する。
- `PopupHost` と `ItemTemplate` は必須。テンプレートは呼び出しごとに新しい Widget を返す。
- `MaxSuggestions` は正数で既定20件。`PopupSize` は正の有限サイズで既定240×160。
- `LayoutProvider`、`IsReadOnly`、サイズ指定は TextBox から継承する。

## イベント

`OnTextChanged` は通常の確定文字列変更を通知する。候補確定では文字列を置き換え、`OnTextChanged` を一度だけ通知してから `OnSelected` を呼ぶ。通知中にアンマウント、宣言置換、別の編集や Popup 再開が発生した場合は古い確定の `OnSelected` を呼ばない。IME の未確定文字列は `OnCompositionChanged` で扱う。

## キーボードとポインター

修飾キーなしの上下矢印で候補を開く。初期候補は先頭で、開いた後の上下矢印は末尾と先頭を循環する。Enter の初回キー押下は現在候補を確定し、Escape は候補だけを閉じる。候補行のポインター操作も同じ確定処理を通る。

## 制約

大文字小文字を区別しない Ordinal 部分一致で検索し、元の順序を保つ。重複除去は Ordinal のため `Tokyo` と `tokyo` は別候補である。空入力は全候補を件数制限して表示し、一致なしでは開かない。全件を同期走査するため、大規模データや非同期検索には向かない。

IME 変換中は候補を開かない。読み取り専用では編集と候補確定を行わない。Escape、宣言更新、アンマウントで借用 Popup の要求を解放し、古い要求からの確定を無視する。ホスト自身は破棄しない。描画と文字位置指定には入力用 LayoutProvider が必要で、自動テーマやグローバルホストは提供しない。

## 関連

[DatePicker](date-picker.md)、[TimePicker](time-picker.md)。

## ソース

- `src/UI/Lumyte.UI.Collections/Compose.Autocomplete.cs`
- `src/UI/Lumyte.UI.Collections/AutocompleteElement.cs`
- `tests/UI/Lumyte.UI.Collections.Tests/AutocompleteTests.cs`
