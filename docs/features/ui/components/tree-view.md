# UI：ツリービュー（TreeView）

項目の親子関係と開閉状態を示します。

## 階層

`childrenSelector` で子項目を指定します。

<!-- lumyte:example id=try-tree-view kind=drawing2d -->
```csharp
using Lumyte.UI;
using Lumyte.UI.Collections;
using static Lumyte.UI.Compose;

return UiPreview.WithText(font =>
    TreeView<string>(roots: new[] { "資料" }, keySelector: item => item,
        hasChildren: item => item == "資料",
        childrenSelector: _ => new[] { "見積書.pdf", "請求書.pdf" }, height: 144)[
        TreeViewFactory<string>().Item()[
            (item, _) => Text(value: item, height: 36)]
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
```

## Playground

`indentation` で子の字下げ幅を変えられます。

左の開閉マークを押すと、展開中の項目が `expandedKeys` に反映されます。

## 見本の補足

「資料」の左の開閉部分を押します。子のファイルを隠してから、もう一度開いてください。

[親子関係なしで選ぶ](../components/list-box.md) — 階層が一段だけなら一覧の方が操作は少なくなります。

## 状態とイベント

`hasChildren` で展開できる行を示し、展開時に `childrenSelector` で中身を渡します。

## テーマ・スタイルのリファレンス

- **テーマ経由の設定**：一覧本体の専用ThemeKeyなし。
- **継承と適用範囲**：選択色・罫線・背景を一括指定するテーマ登録はありません。
- **個別指定・制限**：`itemTemplate` で生成するノードの内容にText・Button等を配置し、それぞれのテーマ対応を使います。仮想化の有無でテーマキーが増えることはありません。別Surfaceの候補表示はpopup host側のContext供給も確認してください。

[テーマとStyleの基本](../styling.md) ／ [部品別対応一覧](../styling/reference.md) ／ [文字設定の全項目](../styling/typography.md)

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `roots` | 空 | 親項目 |
| `expandedKeys` | 空 | 開いている行 |
| `indentation` | 16 | 階層ごとの字下げ |

## キーボードとアクセシビリティ

開閉部分と行選択は別操作です。親を閉じたとき、子がフォーカス対象に残らないことを確認します。

## 注意点

同じ名前のファイルがあるなら、ファイル名ではなくフルパスなどをキーにします。

## 関連部品

[ListBox](list-box.md) ／ [DataGrid](data-grid.md) ／ [使い方を組み合わせる](../tree-view.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Collections` の TreeView 定義](../../../../src/UI/Lumyte.UI.Collections/Compose.TreeView.cs)
