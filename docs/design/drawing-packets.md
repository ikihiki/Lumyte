# 外部資産を参照する64bit ID付き2D描画パック

## 方針

文字描画システムがfont、glyph、Unicode連続範囲単位のMTSDF生成・テクスチャ、文字列配置を管理する。2Dへ渡すのは通常の距離場画像、path、paint、transform、clipの描画命令列とする。2Dはglyph ID、font、文字列、atlas割り当てを知らない。

小さい命令列を不変の描画パックとして登録し、64bit IDで参照する。2Dはパック単位でCPU解析とGPU描画資産を保持する。同じ仕組みを文字、アイコン、装飾、静的な小図形に使う。本書のパック登録・参照と文字所有MTSDFの経路を実装した。

## 責務

```mermaid
flowchart TD
    A[Text: shapingとglyph cache] --> B[Text: MTSDF生成とatlas所有]
    A --> C[Text: 大文字・表現不能・未準備のpath選択]
    B --> D[通常の距離場画像命令]
    C --> E[通常のfillとstroke命令]
    D --> F[不変の2D描画パックと64bit ID]
    E --> F
    F --> G[文字列: パック参照と局所transformの命令列]
    G --> H[Scene: 配置と可視性]
    H --> I[2D: パック準備cacheと順序付きbatch]
    I --> J[Session: GPU実行と退役]
    J --> K[外部資産leaseの解放通知]
    K --> B
```

| 層 | 所有するもの |
| --- | --- |
| 文字描画システム | glyph identity、輪郭、MTSDF画像、atlas pageとslot、生成job、転送、品質判定 |
| パックstore | 不変命令、子パック参照、外部資産lease、64bit ID |
| 2D Renderer | IDに対応するCPU解析とGPU描画資産、binding、instance、batch |
| Scene／仮想スクロール | 表示する命令列、配置、可視性、保持範囲 |
| Session | deviceごとの予算、資源依存、submission完了、実行中のpin |

2D Rendererのcacheからパックを外しても、文字側のatlasを勝手に削除しない。文字側もパックに参照されているslotを勝手に再利用しない。

## パックの内容と粒度

パックはローカル座標の`DrawList2D`を持つ。画像、距離場、fill、stroke、clip、子パック参照を含められる。パック専用の文字命令や新しいglyph構造は作らない。パックIDは任意の命令列を共有する仕組みである。

テクスチャの生成・割り当て単位はUnicode連続範囲であり、文字ごとのslotは割り当てない。描画参照の小パックは、一文字のfill／halo矩形やpathを単位にできる。この描画パックのIDと、テクスチャの割り当て単位は異なる。同じglyphでもpaint、距離場領域、描画方法が異なる版は別パックでよい。MTSDF画像自体の共有keyには色を含めない。

文字列の命令列は小パックを参照して局所位置と回転を指定する。必要なら文字列全体も親パックにする。haloは全glyph分を先に、fillは全glyph分を後に参照し、元の描画意味を保つ。文字列全体のpanはSceneのtransformだけを更新する。

一パックを一draw callや一command bufferに対応させない。2Dは連続する参照を同じ描画方式・paint・resource条件でinstance化し、元の順序を変えずにまとめる。texture page順の並べ替えや、異なるlayerを越えた統合はしない。

## 64bit IDの契約

`DrawingPacketId2D`は一つの`ulong`を持つ不透明な値とする。0は無効値である。storeがprocess内の単調増加allocatorから発行し、終了まで同じ値を再利用しない。上限に達したら登録を失敗させ、wrapさせない。

IDはglyph ID、native pointer、descriptor index、内容hashではない。同じ内容を再登録しても別IDとし、内容の重複排除は最初の契約に含めない。文字側が自身のglyph／style keyから既存パックIDを検索して再利用する。

一つのIDの命令、子参照、画像領域、描画意味は変更不能とする。内容やatlas bindingが変われば新IDを発行する。実行時のcache keyにはIDに加え、device世代、Renderer部品、必要なtarget条件を含める。同じIDを異なるbackendのGPU資産と同一視しない。

公開の参照命令はstoreとIDを持ち、storeでIDを解決する。IDがprocess内で一意でも、異なるstoreへ渡したIDは拒否する。GPUへ64bit IDだけを送ってnative resourceとして扱う契約ではない。GPU上のinstanceでは2Dが解決した内部indexとbindingを使ってよい。

## 公開API

以下は`Lumyte.Graphics.Drawing2D`へ追加したAPIの主要宣言である。既存の`DrawList2D`、`DistanceField2D`、`DrawDistanceField`、`FillPath`、`StrokePath`を再利用する。

```csharp
public readonly record struct DrawingPacketId2D(ulong Value);

public interface IDrawingResourceLeaseSource2D
{
    // 外部資産の正確な領域・世代を保持する。glyph情報は含めない。
    IDisposable Retain();
}

public sealed class DrawingPacketStore2D : IDisposable
{
    public DrawingPacketStore2D();
    public DrawingPacketId2D Create(
        DrawList2D content,
        IDrawingResourceLeaseSource2D? resources = null);
    public void Release(DrawingPacketId2D id);
    public void Dispose();
}

public abstract partial class DrawingCanvas2D
{
    public void DrawPacket(
        DrawingPacketStore2D store,
        DrawingPacketId2D id);
}
```

`Create`は命令列、子参照、外部資産のleaseを保持する。`resources`が指定されたら登録時に一度`Retain`し、失敗時は取得分を解放する。複数の外部資産は呼び出し側の複合leaseでまとめる。登録済みの子だけを参照でき、閉じたstore、無効ID、退役済みIDは拒否する。後から子を書き換えられないため、参照グラフは登録順のDAGになる。

`DrawPacket`は現在のCanvas transformとclipを持つ通常の参照命令を記録する。外側のtransformはパックのローカルtransformへ合成し、clipは交差する。group opacityやfilterの境界は既存のlayer命令で表現し、参照ごとに意味を追加しない。未登録・別store・退役済みIDは`ArgumentException`、閉じたstoreは`ObjectDisposedException`とする。実際のdeviceとの不一致はSessionのadmission時に拒否する。

次は外部で転送済みのMTSDF領域を小パックとして使う利用例である。`view`、`sampler`、`atlasRegionLifetime`は文字側が所有し、GPU転送は完了済みとする。`source`はtexel矩形、`planeBounds`は文字のローカル矩形である。

```csharp
using var packets = new DrawingPacketStore2D();
var field = new DistanceField2D(
    view, sampler, DistanceFieldEncoding2D.Mtsdf, distanceRange);

canvas.Begin();
canvas.DrawDistanceField(field, source, planeBounds, paint);
DrawingPacketId2D fill = packets.Create(canvas.End(), atlasRegionLifetime);

canvas.Begin();
canvas.Save();
canvas.ConcatTransform(glyphLocalTransform);
canvas.DrawPacket(packets, fill);
canvas.Restore();
DrawList2D label = canvas.End();
DrawingNodeId2D node = scene.Insert(parent, 0, label);

// labelが同じなら命令列を作り直さず、Sceneの配置だけを更新する。
scene.SetTransform(node, labelTransform);
// 利用終了時はSceneから除去し、store所有をReleaseする。
// GPU完了とcache退役後にatlasRegionLifetimeのleaseが解放される。
```

`DistanceField2D`等の既存の借用規則は維持する。生のview参照だけで外部native資産の寿命を保証したとは扱わない。文字の統合経路では必ずslotとtexture/view/samplerを保護するleaseを付ける。

## 参照と退役

参照はstore所有、登録済み親パック、Scene、準備cache、実行中submissionに分ける。Scene登録時とSession admission時には参照グラフを検証してpinする。未admitの単なる`DrawList2D`を持っていることはnative資産のpinを意味しないため、登録前にstore所有を解放しない。

`Release`はstore所有を外し、そのIDを使う新規`DrawPacket`呼出しを閉じる。すでに保持しているSceneや親パックはその内容を最後まで描画できる。既存の保持元からのGPU admissionも許可する。退役前に記録した命令列は、生存中の保持元がある間は追加admissionできる。すべてのleaseがなくなった後のadmissionは拒否する。Renderer cacheの退役は既存のScene無効化と保持予算に従う。実行中の資産はsubmission完了後に解放する。

`Dispose`はすべてのstore所有を同様に閉じる。既存Sceneを壊す強制解放やGPU待機は行わない。すべての参照がなくなった時点で外部leaseを解放し、文字側は初めてslotを再利用できる。既存参照の解放は冪等とし、無効IDへの`Release`は拒否する。

storeの登録・参照計数は同期する。Canvas記録とScene変更のthread制約は既存どおりとする。文字側のlease実装は生成workerやGPU完了threadからの解放に対応し、atlas更新を自身の管理threadへ移送してよい。最終izerによるnative解放を通常の退役方法にしない。

## テクスチャ更新と同期

文字側がatlasへの転送を実行し、GPUで利用可能になった領域だけをパックとして公開する。実装はGPU転送完了後の公開とする。文字側の`AdvanceAsync`が許可した転送の完了を非同期に待ち、次の命令解決から使う。2Dは参照先をsampled resourceとして宣言する。別queueを使う場合、文字側がqueue間同期と所有権移行を完了させる。

同じpageの未使用領域への追加は可能だが、公開済み領域のpixelとpaddingを変更しない。更新は新slot・新パックに作り、元のslotは旧パックの参照がなくなるまで残す。page追加だけで既存パックを無効化しない。

外部画像はIDが不変でもpixelが変わり得るため、2Dは最終pixel cacheを既定で有効にしない。leaseが保護する領域の不変性を`DistanceFieldDrawOptions2D.ImmutableContent`で明示した場合だけ、静止pixel cacheへ利用する。文字側はその領域とpaddingを変更しない。単に外部textureを参照するだけではcache対象にしない。

## 2Dのcache

CPU側はパックの命令解析、pathの前計算、bounds、部品選択を保持する。GPU側はdraw record、描画に必要な幾何buffer、resource bindingを保持する。MTSDFテクスチャは外部資産なので2Dのatlas予算へ重複計上しない。

storeは不変命令と一度だけ作るdevice非依存の前計算を保持する。Rendererのvariantに必要なCPU/GPU派生資産は同じ保持単位で予約・退役し、GPU streamは連続するパック参照のbatch単位で共有する。各パックに独立したGPU bufferを一つずつ割り当てる構成ではない。cacheを追い出しても、登録内容が生きていれば再準備できる。他Rendererの派生資産を巻き込んで削除しない。

カメラ、外側のtransform、viewport clipはinstance側の状態とする。純粋な距離場batchではこれらの変更で不変パックの解析・streamを再生成しない。path混在batchはpixel精度維持のため配置変更で再準備する。pathのpixel精度に依存する準備では倍率帯等をvariant keyに含め、平行移動だけでvariantを増やさない。

パック境界を展開して毎frame全コマンドを再コンパイルする実装にしない。既存の`ContentReferenceCommand2D`と`PrecomputedDrawingContent2D`を基礎に、参照を保持したまま準備結果を再利用する。GPU走査線等、参照を直接扱えない部品のための展開もvariant単位でcacheする。

## 汎用MTSDF描画

2DはMTSDFをfont専用機能として扱わず、通常の距離場画像命令として描く。矩形・距離場・単色paint等の構造から軽量pipelineを選び、Renderer所有atlasであることや内部のglyph識別bitを条件にしない。一般paint、clip境界、距離場端では適切な汎用評価へ戻す。

haloには真の距離のoutsetが必要になる。汎用の距離場描画設定として、RGBを使う塗り境界／Aを使う真の距離境界、およびtexel単位の符号付き境界offsetを追加する。正のoffsetを外向き拡張とし、`distance + offset`から被覆を求める。既存APIのoffsetは0とし、必要な距離範囲とpaddingの確保は文字側が行う。この詳細APIは[GRAPHICS-0083](../adr/graphics/GRAPHICS-0083-retained-glyph-runs.md)の公開宣言に揃える。

## 検証と移行

次を設計の目標とする。未達の条件と測定結果は[性能報告](../performance/text-drawing-packets.md)へ記録する。

- 2Dの通常経路にfont、glyph ID、glyph生成job、atlas割り当てを持たせない。
- 同じIDを別文字列や別Scene nodeから使うと、同一Renderer内の準備が共有される。
- panでパック解析・GPU stream生成・atlas転送が0となる。
- halo→fillの順、透明度、clip、layer、pathとMTSDFの混在が元の描画意味を保つ。
- 新slot公開、旧Scene保持、in-flight、store閉鎖、device再生成でもstale bindingを使わない。
- 無効ID、別store、退役後の新規参照、深い参照列を拒否または明示上限で制御する。
- 小パック数とdraw call数を分けて測り、参照数に比例したdraw call増加を防ぐ。

まず汎用パックとleaseを実装し、既存の外部距離場命令で寿命とcacheを確認する。次に文字側へMTSDF所有を移し、通常命令列とpath選択を生成する。その後、文字専用の2D cache／shader識別を汎用化し、不要になる2D glyph APIを整理する。移行前後は同じfont・地図・label集合でCPU準備、転送、GPU実行を比較する。
