# 固定長リストと等間隔グリッド

`VirtualListLayout<TKey>` と `VirtualGridLayout<TKey>` は `IVirtualLayout<TKey>` を実装します。検索ごとに矩形に交差する行・列を計算し、要求ページの件数だけキーと内容のリビジョンを問い合わせます。全要素の記述子は作成しません。区間の終端は含みません。

## リスト

```csharp
var rows = new VirtualListLayout<int>(
    count: 100_000, itemExtent: 24, crossExtent: 320,
    key: index => index);
var ranges = VirtualScrollRanges.ForList(preload: 48, retention: 240);
VirtualView view = ranges.CreateView(new VirtualBounds(0, 120, 320, 240));
```

行 5〜14 が表示され、3〜16 が準備対象になります。保持は画面の上下に各 240 の距離まで優先します。横方向の場合は、レイアウトと `ForList` の両方に `axis: VirtualAxis.Horizontal` を指定し、画面の X 座標を動かします。

UI 要素の実体化範囲だけが必要な場合は `VirtualIndexRange.Calculate(count, extent, offset, length, overscan)` を使います。最後の引数だけは距離ではなく前後に追加する項目数です。戻り値の `Start` 以上、`End` 未満を構築します。

## グリッド

```csharp
var tiles = new VirtualGridLayout<(int X, int Y)>(
    columns: 1 << 20, rows: 1 << 20, cellWidth: 1, cellHeight: 1,
    key: (x, y) => (x, y));
var ranges = new VirtualScrollRanges(PreloadX: 1, PreloadY: 1, RetentionX: 3, RetentionY: 3);
VirtualView view = ranges.CreateView(new VirtualBounds(123, 456, 3, 3));
```

この例の単位はタイルです。3×3 を表示し、5×5 まで準備し、9×9 までの内容を優先して保持します。外側の余白も可視領域から測ります。どちらかの軸の表示長が 0 なら先読みもしません。グリッドは原点から始まり、指定した列数・行数の外側に要素を作りません。

## キー、更新、ページ

描画結果をリングに保持する `VirtualScroll` には `scroll.Update(view, rows, rows.GetAddress)` または `scroll.Update(view, tiles, tiles.GetAddress)` を使えます。`GetAddress` は画面座標に依存しない列と行を返します。縦リストは列が 0、横リストは行が 0 です。

レイアウトと内容の供給元を `VirtualViewport<TKey, TValue>` に渡し、スクロール位置が変わるたびに `Update(view)` を呼びます。予算と進行方法は [VirtualViewport](README.md) を参照してください。

キーは同時に存在する各要素に一意な値を割り当てます。並べ替えがある場合は位置から独立したデータの ID を返します。内容が変わった場合は `revision` 関数の戻り値を更新し、キーまたはリビジョンの変更後に `Invalidate()` を呼びます。同じキーとリビジョンの内容は移動後も再利用できます。

直接 `Query(bounds, maximumItems, continuation)` を呼ぶ場合、最初は `null`、次のページには直前の結果の `Continuation` を渡します。戻り値が `null` なら検索終了です。レイアウト、検索範囲、世代のいずれかが変わったら最初から検索してください。
