# ページを切り替える（Pagination）

前・次と有限個のページボタンを表示する。ページ数が多くても、全ページのWidgetを作らない。

## Playground

見本を実行し、通常のButton入力で位置の切り替えを試せる。

## 使用例

入力と描画を行うUIホストの構築は省略する。Textには継承する `UiTextContext` の文字サービスを供給する。

```csharp
using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

static Widget Build(int count, int page, System.Action<int> changed)
{
    return Pagination(pageCount: count, pageIndex: page, onPageChanged: changed,
        pageTemplate: index => Text(value: (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)),
        previousContent: () => Text(value: "前"), nextContent: () => Text(value: "次"),
        width: 304, height: 28);
}
```

## プロパティと通知

- `PageCount` は0以上のページ数である。`PageIndex` は0始まりの宣言値で、負数を拒否し、有効範囲へ通知せず丸める。
- `PaginationElement.PageIndex` は採用済み位置を返す。結果が空なら-1で、前・次の両方を無効化する。
- `VisiblePages` は1〜31、既定7である。前・次を含む実体数は `VisiblePages + 2` 以下となる。
- `PageTemplate`、`PreviousContent`、`NextContent` は新しいWidgetを返す必須関数である。
- `OnPageChanged` はユーザーが別ページへ移動した後に一度通知する。

## 操作と制約

各ボタンは通常のButtonとして操作する。現在ページは無効化する。件数や宣言値が変わると新範囲へ静かに採用し、データ取得は実行しない。データの読込状態、失敗、ページサイズは利用側が管理する。

宣言と外部リストは利用中に並行変更しない。同じ宣言の再準備では採用済み状態を保持し、新しい宣言では初期値を通知せず採用する。古い宣言のコールバックは破棄する。

## 関連

- [部品カタログ](../components.md)
- [レシピ集](../recipes.md)

## ソース

- `src/UI/Lumyte.UI.Controls/Compose.Pagination.cs`

## テーマ・スタイルのリファレンス

専用のStyleとThemeKeyを追加せず、子の既存部品の継承テーマを使う。

| 役割・適用先 | 外観の型 | 未指定時の標準解決値 |
| --- | --- | --- |
| ボタン | `ButtonStyle` | 継承テーマの標準Button |
