# 図形・文字・画像・SVG を重ねる

[コインラン](../game/README.md)では背景、コイン、プレイヤーの順に描いています。コインだけを画像に置き換える場合も、移動や当たり判定はそのまま使えます。

## 座標をそろえる

[基本図形](drawing2d/shapes.md)の円は **中心と半径**、矩形は **左上と幅・高さ** で位置を決めます。中心 (80, 60)、半径 8 のコインにスプライトを重ねる場合、描画先は (72, 52) を左上とした 16 × 16 の矩形です。画像の余白まで当たり判定に含める必要はありません。

- **単色の円や矩形**：[FillCircle](drawing2d/paint.md) や [FillRect](drawing2d/rect.md) の Playground で大きさと色を決めます。`Canvas2D` は命令を記録し、`End` で `DrawList2D` を返します。
- **画像**：[デコードとテクスチャの準備](../resources/images.md)を済ませて、[DrawImage](drawing2d/image.md) で画像のどの部分をコインの位置に置くか指定します。ファイルを毎フレーム開きません。
- **文字**：[文字システム](text-browser.md)でスコアを組み、[幅を測って](drawing2d/text-bounds.md)から [DrawText](drawing2d/text.md) で描きます。文字数と表示幅は一致しません。

## 静的なベクター画像を使う

デスクトップでコインの輪郭を拡大して描くなら、[SVG を 2D で描く](drawing2d/svg.md)の例で `SvgDocument2D.Parse` と `Draw` を使います。背景に道路や建物を重ねる場合は、[2D で地図を描く](drawing2d/map.md)でタイルの形と描画順を決めます。

## レイヤーが必要になるとき

背景を残してプレイヤーだけをぼかすなら、プレイヤーを別の描画先に記録し、そこにだけ[画像エフェクト](../../../src/Graphics/Lumyte.Graphics.ImageEffects/README.md)を適用して合成します。単純な前後関係だけなら記録順で十分です。

[2D API とクリップ](../../../src/Graphics/Lumyte.Graphics.Drawing2D/README.md) ／ [レイヤーと RenderGraph](../../../src/Graphics/Lumyte.Graphics.Drawing2D.RenderGraph/README.md) ／ [GPU の処理を追う](gpu.md)
