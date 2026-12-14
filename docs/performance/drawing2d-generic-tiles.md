# 汎用2Dタイルと準備資産の検証

## 実装した経路

`Renderer2D.Tiling`による画面分割と、`RequestPreparation`／`AdvancePreparationAsync`によるローカル解析を独立して選べる。既存のPrepare overloadでも画面タイルを使える。保持型sceneの新しいPrepare overloadは、view変換とCPU／copy予算を明示してframeを返す。Mapには依存しない。

画面tileはprepared page内の順序付きrangeとして記録する。共通の全画面rangeを各tileへ複製せず、記録時に順序通りに併合する。出力のscissorだけを切り替え、AA、paint、clipの評価座標を変えない。追加のtile用GPU scratchや色画像cacheは使わない。

CPU解析は不変contentと品質profileを共有keyにし、viewportで切らずに保持する。実際の物理倍率に適合するprofileを選び、必要なら別の品質variantを要求する。外部で構築したPrecomputedDrawingContent2Dも直接取り込める。画面外で準備した内容も、移動後に同じ解析を利用できる。明示的な事前準備を持つstrokeは派生形状も共有し、品質を変更した場合は別の派生形状を要求する。同じcontentの倍率要求だけが変わっても、実行中の解析は完了させる。

GPU側は、完了が確認された不変の数値payloadだけをbit単位で照合する。全体が一致する場合は同じbufferを参照する。先頭が一致する場合は共有元を保持してdevice内copyを記録し、残りだけをCPUからuploadする。GPU内copyの完了後に共有元の使用権を返す。descriptorの直接更新方針は変更しない。

## 転送と予算

GPU初期化のcopyをelement単位に分け、未初期化の資産は描かない。`MaximumUploadBytes`は0か256byte以上を受け付け、device内copyも保守的に含める。frameのRetireでcopy位置を確定し、AbortUnsubmittedではそのframeの位置を戻す。常駐済みの資産はupload予算0でも描ける。

CPU上限にはqueue、解析、retained frameが保持する解析・plan・payload照合用配列を共有ownerごとに課金する。GPU側のadmissionはretained資産とstagingを含む保守的なallocation量で検査する。これらは論理的な所有量の検査であり、driver全体や準備中の一時的なnative確保の物理上限ではない。Progressiveの予算不足は理由付きPending、描けない単位はFailedとして報告し、frameを完成画像とは扱わない。

## 実GPUの画素比較

Windows上のwgpuと独自Direct3D12で、画面tile辺長32／64／128、193×145の端数target、DPI 1.25を使用する。画面分割の有無と、従来の準備／共有解析を使う準備を比較する。通常rendererの実画素を参照し、許容差を設けない完全一致で検査する。

比較する内容は次のとおり。

- 全tileを覆う半透明の大きい面、穴、自己交差、NonZero／EvenOddの塗り。
- round joinのstroke、gradient、任意path clip、同じcontentの重なる配置。
- 小数平行移動、回転、非一様拡縮、画面外からの大きい移動。
- 4KiBごとの転送と、未提出copyの取消し後の収束。
- 転送停止中の未初期化資産の非表示、常駐後の転送予算0での表示。
- 移動後にCPU解析のbuild数が増えず、GPU payloadの再利用計数が増えること。

テストは`SpatialDrawingGpuTests`の3件で、実画像比較は合計28組。新しい実行経路の局所比較であり、全方式・全入力の画素一致を保証する件数ではない。

## 寿命と既存経路

単体では、準備要求の共有、取消し、中断、外部解析の取り込み、倍率別の要求、request数とメモリ予算、同一pixelの所有とrange順序を検査する。NaN payloadのbitの違い、未確認データの非共有、GPU内copyの共有元の寿命、解放失敗時の再試行、frame slotの回収、予算不足と未対応単位の報告も対象とする。

既存の2D全体、MapsのCPU／GPU、UIの保持型・レイヤー・検証を回帰する。ログは`artifacts/maps-live-profile/spatial-unit-tests.log`、`spatial-maps-tests.log`、`spatial-gpu-tests.log`、`spatial-ui-tests.log`へ保存する。新しい機構のFPSや高速化率は、この画素・寿命検証からは主張しない。

2D単体542件、Maps CPU／GPU123件、UIの保持型・レイヤー・検証25件が合格した。Releaseのビルド・検査は警告とエラー0。Markdown全体のlintも合格した。
