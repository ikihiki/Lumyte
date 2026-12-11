# 文字側がMTSDFを所有する文字列描画

## 方針

通常の文字はMTSDFで描き、MTSDFで表現できないものや品質・容量条件に合わない大きい文字はpathで送る。MTSDFの生成とatlasの所有は文字描画システムへ置く。2Dへ渡すのは画像、距離場、path、paint、transform、clipからなる通常の描画命令列であり、glyphやfontを渡さない。

小命令列を[64bit ID付き描画パック](drawing-packets.md)として登録し、文字列から参照する。この責務分担と公開APIを実装した。

## 処理の流れ

```mermaid
flowchart TD
    A[文字列・font・組版条件] --> B[Text: shapingとlayout cache]
    B --> C[Text: glyph形状と配置]
    C --> D[Text: 描画品質と必要倍率の判定]
    D --> E[Text所有のMTSDF atlas]
    D --> F[path命令]
    E --> G[距離場画像命令]
    F --> H[汎用2D描画パック]
    G --> H
    H --> I[文字列: パック参照と配置の命令列]
    I --> J[Sceneと2D Renderer]
```

## 文字側で保持するもの

| 単位 | 保持内容とkey |
| --- | --- |
| glyph形状 | font内容、face、glyph ID、variation、outline条件、塗り規則 |
| layout | 文字列、組版条件、glyph順序、advance、cluster、局所配置 |
| MTSDF資産 | font snapshot、Unicode連続範囲、解像度帯、距離範囲、生成仕様の版 |
| 範囲テクスチャ | 固定セル規則、padding、転送状態、参照lease。文字ごとの領域allocatorは持たない |
| 小描画パック | 距離場またはpathの通常命令。resource binding・paint等が変われば新ID |
| 文字列命令列 | 小パック参照、各glyphの位置と回転、halo→fillの順序 |

Unicodeだけで共有せず、合字、font fallback、variationを区別する。色、カメラ位置、文字列そのものはMTSDF資産のkeyへ含めない。色変更で描画パックの版が変わっても同じ画像を使う。

文字システムはdeviceに紐づく描画contextを持つ。同じcontextを複数の2D Rendererから参照できるが、異なるdevice間でGPU textureを共有しない。SceneやMapはcontextのatlasを直接操作しない。

## 16バイトの資産key

`MtsdfCacheKey2D`は`ulong SourceId`、`uint FirstScalar`、`ushort Resolution`、`ushort DistanceRange`のreadonly値型とする。輪郭供給元へ内部IDを一度だけ発行し、keyにmanaged参照を入れない。供給元instanceごとのIDはprocess内で一意で、再利用せず、永続化しない。blockサイズ・device・生成仕様はcontextに固定される。

解像度は整数指数から`1.03125 × 2^指数`へ復元する。要求密度を覆う最小段階を選び、回転の数値誤差が通常の2倍境界をまたいでも同じコードにする。距離範囲は¼ texel刻みの最近傍区分を選び、生成には区分上端を使う。要求8 texelならコード32、生成値8.125 texelである。半端な要求値をそのままkeyに残さない。

実際の生成とcell上限検査は復元値で行うため、先に登録した未量子化値で画像の品質が変わることはない。上限を超える要求はpathになる。量子化は必要密度とhalo距離を下回らないが、追加余白によってcell上限近傍の文字がpathへ切り替わる場合がある。

## Unicode連続範囲を管理単位にする

既定では32個の連続したUnicode scalarを一つの生成・転送・GPUテクスチャ・退役の単位にする。文字ごとの空き矩形探索、slot予約、再配置は行わない。範囲内で未対応の文字にも位置を予約し、後から位置を詰め直さない。

```text
first = scalar & ~(blockSize - 1)
index = scalar - first
x = (index % columns) * cellWidth
y = (index / columns) * cellHeight
```

8列を基本とする固定セル配置を使う。cell寸法はその範囲全体の距離場を生成して決め、8 texel単位で揃える。参照領域の位置は上の算術で決まり、文字ごとの割り当て表を持たない。文字のplane boundsや距離範囲等の描画metricsは保持する。

生成workerは範囲全体のcanonicalな輪郭をfont snapshotから取得し、一枚のRGBA画像として公開する。内部で各セルの距離を評価するが、jobやGPU allocationは文字単位に分割しない。全体の転送完了まで範囲を公開せず、転送用CPU pixel bufferはGPU完了後に解放する。範囲のmetadataとGPUテクスチャは参照leaseで保持する。

`UnicodeGlyphSource2D`は元の文字組みengineを解放した後も範囲を取得できるmanaged font snapshotである。font、variation、shaping feature、localeを混同しない。実際の配置済み形状が範囲内のcanonical形状と一致しない場合は、その文字をpathで送る。

## 合字と正規化

Mapのplain textでは`ParleyTextOptions2D.NormalizeForMtsdf`を使う。NFCを適用し、Alphabetic／Arabic Presentation Formsの互換分解があるものを通常文字列へ戻す。`liga`、`clig`、`dlig`、`hlig`は既定で抑制し、明示的なfeature指定は維持する。

必須の合字や文脈依存形を壊して一文字ずつへ分割しない。単一scalarと一つのglyphが対応しない結果、またはcanonical形状と一致しない結果はpathにする。装飾済み範囲や編集用offsetを持つlayoutではこの正規化を拒否し、元の文字列と位置情報を保つ。

## 通常のMTSDF描画

文字側がMTSDFを生成・転送し、GPUで使用可能になった領域を通常の`DistanceField2D`／`DrawDistanceField`命令で公開する。RGBは角を保つ塗り、Aは真の距離を使うhalo等に用いる。Aを文字色のalphaとして扱わない。

fill用とhalo用の小パックを必要に応じて別々に登録する。haloはrunの全glyphを先に、fillはその後に参照する。小パック単位でhalo＋fillを交互に並べ、重なりを変える構成にしない。

2Dの軽量shaderは通常の距離場命令の構造から選ぶ。外部管理のMTSDFでも同じ経路へ入れるようにし、2D所有glyphやatlasの識別に依存しない。paintとclipは2Dの一般機能で合成し、未対応の組合せだけ通常の汎用描画へ送る。

## pathを選ぶ条件

描画方法の判断は文字側が行う。画面上の必要texel密度、距離場の有効範囲、生成寸法・容量、品質検証の結果で選択する。大きい文字は固定のfontサイズだけで判断しない。

| 状態 | 文字側が渡す命令 |
| --- | --- |
| 有効なMTSDFが常駐 | 距離場画像パックの参照 |
| 別の解像度帯を準備中 | Try取得は未完了。Mapは以前の準備済み表示を拡大・縮小 |
| 初出glyphで使用可能な画像がない | Try取得は未完了。Mapは位置を示すアイコンを表示 |
| 大きい文字で生成寸法や品質条件を超える | 元の輪郭のfill／strokeパック |
| 距離場で意味を保てない形状・halo | 元の意味を持つpathパック |
| 色glyph・画像glyph | 通常の色画像やpaint命令 |

必要倍率を2の冪の解像度帯へ切り上げる。帯を跨ぐと新しい範囲を生成し、未準備の帯では完成命令の公開を待つ。互換用GetDrawingだけは一時pathを返す。通常の日本語を輪郭の複雑さだけで除外せず、生成失敗や容量制限の理由を記録する。必要なMTSDFと恒久pathがすべて揃った文字列を公開し、halo・layer等の意味と順序を維持する。

pathは2Dへ通常命令として渡し、Builderで選んだ図形部品で描く。GPU走査線が扱えない入力は、その部品の標準fallbackへ送る。2DはMTSDFを生成するためにpathをglyphへ再解釈しない。

## 非同期準備とatlasの寿命

可視領域で画像がないglyph、可視領域の品質更新、スクロール先読みの順に要求を処理する。同じkeyの生成をまとめ、worker数・待機件数・生成中byte・毎frameの転送byteを独立して制限する。CPU生成の完了は待たない。`AdvanceAsync`は許可した転送のGPU完了を非同期に待ってから公開するため、その待ち時間はframe全体の計測へ含める。

初期統合では、転送完了後に新しいパックを公開する。古いMTSDF版やpath版からの切替は文字列命令列を新しい版へ交換して行う。描画中のパックや公開済みatlas領域を直接変更しない。

パックstoreへ渡す汎用leaseで、正確なatlas領域とtexture/view/samplerを保持する。Scene、親パック、2D準備cache、in-flightの参照がなくなるまでは領域を再利用しない。新slotへの更新は新パックIDを使い、旧slotを旧参照の退役まで保持する。

文字cacheから外しても2Dから参照されている領域は回収できない。新規公開を閉じて2D cacheの退役を要求し、既存Sceneやsubmissionの終了を待つ。予算が足りなければ先読みを延期し、画像のない文字はpathで表示する。破棄済みglyphを黙って別領域へ差し替えない。

## スクロールとMap

文字列の局所配置が同じpanでは、保持した文字列命令とパックIDを再利用し、Scene／viewportのtransformだけを更新する。道路沿い配置が変わったときは参照の位置・回転を更新し、MTSDF画像と小パックを再利用する。

Mapはlabel候補、衝突判定、anchor、可視性を管理する。文字描画contextへPrepareで事前要求し、TryGetDrawingが成功した通常命令列だけをSceneへ保持する。
待機できる用途はGetDrawingAsyncでCPU生成・GPU転送の進行も含めて取得できる。同じcontextの操作はawaitをまたいでも直列にする。Mapや2Dへatlas割り当てを持ち込まない。

現実装は可視labelの要求順に範囲を生成し、worker数の上限を超えた要求も容量内でFIFOへ保持する。先読み専用の優先queueは未実装である。全登録文字列を毎frame再shapingせず、内容revisionと範囲への出入りから更新する。非表示のパックと画像は予算内で保持し、復帰時に再利用する。

## 診断と成功条件

文字側ではshaping、MTSDF検索、生成、転送、方式判定、文字列命令列の更新を測る。2D側ではパックhit/miss、CPU解析、variant構築、instance更新、命令記録、GPU実行を測る。atlas容量は文字側、派生描画資産は2D側に計上する。

現実装のfallbackカウンタは描画要求ごとの累積値であり、初出・転送待ち・予算・サイズ・形状・生成失敗を合算する。理由別の診断は今後の追加項目である。文字列数だけでなくglyph数、区間数、pixel面積、CPU/GPU時間を記録する。

設計上の目標は次のとおりとする。全項目の達成を意味せず、現状の制約は下記と性能報告に記録する。

- 2Dへglyphやfontを渡さず、通常のMTSDF画像・path・パック参照で描画できる。
- 同じIDの準備結果を複数文字列で共有し、小パックの数だけdraw callを増やさない。
- 暖機済みpanではshaping、MTSDF生成・転送、パック再解析、GPU stream再生成が0になる。
- 大文字や表現不能な入力をpathへ切り替えても、halo・透明度・clip・layerの意味が保たれる。
- atlas再利用、cache退役、store閉鎖、device再生成で古いbindingを使わない。
- 冷間、暖機済みpan、初出を含むpan、大移動と復帰を分け、同じ表示内容で16.67msの全体予算を評価する。

## 移行

既存のpath展開は互換経路として残す。最適化経路は文字所有のUnicode範囲テクスチャと汎用描画パックで実装し、2Dへ文字固有APIを追加しない。MapのDisplayRevisionが変わらない静止中でも文字資産の公開を進め、実際に参照パックが変わったlabelだけをSceneへ再登録する。

この構成の測定条件と結果は[文字描画パックの性能計測](../performance/text-drawing-packets.md)を参照する。新しい公開契約は[GRAPHICS-0083](../adr/graphics/GRAPHICS-0083-retained-glyph-runs.md)に記録する。

## 現実装の制約

範囲テクスチャはcontextの容量上限まで保持し、自動LRU退避は行わない。上限後の新規範囲はpathになる。CPU画像予算は生成・転送pixelを対象とし、font snapshotやoutlineのmanaged容量は含めない。転送pixelはGPU転送完了後に解放する。

2Dは連続する通常命令を順序付きbatchにまとめる。純粋な距離場batchでは共通transformを更新して再利用するが、path混在batchはpixel精度を守るため配置変更で再準備する。静止時は単色pathと不変距離場の混在もraster cacheに載せる。pathと未対応paintの描画部品はBuilderのfallback設定を使い、文字側で標準Rendererへ固定しない。

TTCの登録は先頭faceへ固定する。collectionの登録順に依存すると、shapingと別engineで取得した範囲輪郭が別faceになるためである。
