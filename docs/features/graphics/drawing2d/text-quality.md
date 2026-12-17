# 文字の準備と距離場（MSDF・MTSDF）

まずは [DrawText](text.md) で正しい位置と書体を確認します。表示を滑らかにしたいときは、**毎回組み直しているのか、同じ輪郭を何度も描いているのか**を分けて調べます。

## 動くラベルなら配置結果を使い回す

地図をスクロールすると地名の位置が変わります。文字列や書体が同じなら `TextLayout2D` を保持し、`DrawText` の原点だけを変えます。輪郭はベクターで、描画するたびに文字を画像へ焼き付ける必要はありません。

単一の塗りを共有するラベルなら [DrawGlyphRun](text-glyphs.md) も選べます。縁取りも必要な場合は [DrawTextRun](text-run.md) を試してください。

## 大量のラベルに距離場を使う

距離場は輪郭までの距離を画像に記録し、描画時に輪郭の内外を復元する方式です。文字ごとの小さな画像を並べたテクスチャをアトラスと呼びます。

- **MSDF** は複数の色チャンネルに異なる辺の情報を入れます。拡大しても角を保ちやすくなります。
- **MTSDF** はさらにアルファチャンネルに符号付き距離を入れ、縮小時にも使います。このアルファは文字の不透明度ではありません。
- **カラーグリフ** は距離場に変換せず、[元の塗り](text-color.md)を保ちます。

[ブラウザーの総合サンプル](../text-browser.md#複数の言語と描画方式を一度に見る)では同じ `OAV` を使って両方式を描きます。画像を自分で用意する場合は [DrawDistanceField](distance-field.md) を参照してください。

## 固定の見出しを一度だけ準備する

`layout` を作成済みとし、`device` に対応するコマンドバッファーを `commands` とします。以下は記録順を示す抜粋です。

```csharp
using var title = await DistanceFieldText2D.CreateAsync(
    device, layout, pixelsPerUnit: 1, distanceRange: 8,
    mode: DistanceFieldMode2D.Mtsdf);
title.RecordUpload(commands);
title.Draw(canvas, new Vector2(20, 30));
// このスコープ内で、転送 → 描画の順に送信し、GPU 完了まで待つ。
```

`RecordUpload` は転送命令を記録するだけで、自動送信や完了待ちはしません。`Draw` は 2D の記録へ追加する操作です。アトラスを読む前に転送結果が見えるようにし、最後の [GPU 処理が完了](../gpu.md)するまで `title` を破棄しません。毎フレーム生成すると準備の利点がなくなります。

## 表示する文字列が変わる場合

数字や地名を継続的に更新する場合は、`TextDrawingContext2D` で文字の準備とアトラスを管理できます。フォントをすべて登録してから、文字サイズが固定なら `CreateFixedSizeStyle`、要求ごとに変わるなら `CreateVariableSizeStyle` を使います。

1. `Prepare` で必要な文字列を知らせます。`physicalScale` には論理座標から物理ピクセルへの倍率を指定します。
2. フレームの準備で `AdvanceAsync` を呼び、生成が終わった分の転送を進めます。同じコンテキストを複数の処理から同時に変更しません。
3. `TryGetDrawing` に成功したら `PreparedText2D.Commands` を [DrawContent](content.md) で記録します。まだ使えないときは前の表示を残すなど、待たずに済む表示を決めておきます。
4. 準備済みの記録を後で使うときは `Retain()` のリースを保持し、使用完了後に解放します。登録フォントを変更した場合はスタイルも作り直します。

距離場を使うと生成、転送、画像の保持が必要になります。切り替える前後でフレーム時間と `Statistics` のアップロード量を比べます。[準備と寿命の詳細](../../../../src/Graphics/Lumyte.Graphics.Text/README.md) ／ [文字システムの目次](../text-browser.md)
