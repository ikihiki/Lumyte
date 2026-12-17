# 図形・文字・画像・SVG を重ねる

[コインラン](../game/README.md)では背景、コイン、プレイヤーの順に描いています。コインだけを画像に置き換える場合も、移動や当たり判定はそのまま使えます。

## 座標をそろえる

[基本図形](drawing2d/shapes.md)の円は **中心と半径**、矩形は **左上と幅・高さ** で位置を決めます。中心 (80, 60)、半径 8 のコインにスプライトを重ねる場合、描画先は (72, 52) を左上とした 16 × 16 の矩形です。画像の余白まで当たり判定に含める必要はありません。

- **単色の円や矩形**：[FillCircle](drawing2d/paint.md) や [FillRect](drawing2d/rect.md) の Playground で大きさと色を決めます。`Canvas2D` は命令を記録し、`End` で `DrawList2D` を返します。
- **画像**：[デコードとテクスチャの準備](../resources/images.md)を済ませて、[DrawImage](drawing2d/image.md) で画像のどの部分をコインの位置に置くか指定します。ファイルを毎フレーム開きません。
- **文字**：[文字システム](text-browser.md)でスコアを組み、[幅を測って](drawing2d/text-bounds.md)から [DrawText](drawing2d/text.md) で描きます。文字数と表示幅は一致しません。

## 静的なベクター画像を使う

デスクトップの [SVG アダプター](../../../src/Graphics/Lumyte.Graphics.Svg/README.md)を使う場合は、圧縮していない UTF-8 の SVG を一度解析します。次は用意済みの `svgUtf8Bytes` と `canvas` に対する抜粋です。

```csharp
using Lumyte.Graphics.Svg;

var svg = SvgDocument2D.Parse(svgUtf8Bytes);
canvas.Begin();
svg.Draw(canvas);
var drawing = canvas.End();
```

外部リソースを読み込まず、任意の Web ページやアニメーションを再生する仕組みではありません。現時点でこのアダプターはブラウザー用ではありません。

## レイヤーが必要になるとき

背景を残してプレイヤーだけをぼかすなら、プレイヤーを別の描画先に記録し、そこにだけ[画像エフェクト](../../../src/Graphics/Lumyte.Graphics.ImageEffects/README.md)を適用して合成します。単純な前後関係だけなら記録順で十分です。

[2D API とクリップ](../../../src/Graphics/Lumyte.Graphics.Drawing2D/README.md) ／ [レイヤーと RenderGraph](../../../src/Graphics/Lumyte.Graphics.Drawing2D.RenderGraph/README.md) ／ [GPU の処理を追う](gpu.md)
