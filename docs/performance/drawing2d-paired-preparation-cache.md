# 2D準備資産のCPU・GPU寿命の統一

## 所有単位

GPU走査線の逐次描画経路を、表示slotと準備資産cacheに分けた。準備資産は不変の元命令とCPU解析、GPUバッファ、進行中の準備taskをまとめて所有する。表示slotは資産を参照し、画面外へ出たことだけでは資産を解放しない。

`DrawingPreparationAssetCache2D`が所有し、`ProgressiveFillRenderer2D`は現在の表示順だけを管理する。同じ論理単位について複数の視点の資産を残せる。以前の内容と視点へ戻った際は、完全一致する資産を選び、CPU再準備とgeometry等の再転送を省く。

CPU側の記録が作り直された場合も、展開した命令の順序、形状、paint、変換、clipを照合する。単なるオブジェクト参照や事前計算結果の差し替えで再準備せず、実際の色やclipの変更では失効する。一致結果は表示slotで保持し、同じframe入力を毎回展開して照合し直さない。

CPUだけを残してGPUだけを退避する処理は行わない。予算圧迫時は非表示の資産から最近使っていない順で選び、そのCPU定義・解析とGPU資源をまとめて解放する。共有する入力ownerは一度だけ計上し、最後のcache参照がなくなるまで保持する。

## 準備中と描画中の扱い

画面外へ移動した準備taskも同じcacheへ残す。可視の要求を優先し、非表示のtaskは協調的な中断点で止め、余った準備時間で進める。予算による退避では取消後のtask終了を待ってから両方の資源を解放する。

表示中の資産はGPU完了まで固定する。描画先のサイズ、DPI、device世代等でrendererを作り直す場合は、CPUとGPUのcacheをともに解放する。pipelineや一時coverage atlas等の共通資源はrenderer世代の所有者が管理する。

準備完了には、CPU解析とGPUバッファの割り当てが終わり、初回転送を待つ状態もある。画面外で準備しただけの資産は初回表示時に転送する。一度描画した資産がcacheへ残る場合、再表示時の転送は不要になる。

## 予算と計数

Mapサンプルの既定上限はCPU推定保持量1GiB、GPU保持量1GiB、準備中を含む1024資産である。いずれかの上限で一つの資産を退避する。次の環境変数で変更できる。

| 設定 | 対象 |
| --- | --- |
| `LUMYTE_2D_CACHE_CPU_BYTES` | 2Dの入力owner、主要なCPU解析配列、管理項目の推定量 |
| `LUMYTE_2D_CACHE_GPU_BYTES` | 資産ごとのGPUバッファとupload buffer |
| `LUMYTE_2D_CACHE_ENTRIES` | 視点別の資産と準備taskの合計数 |

共有pipeline、renderer世代で持つ一時atlas、driverの内部割り当ては資産ごとの保持量に含めない。CPU計数は保守的な推定であり、managed heap全体の実測値ではない。準備中に増える量は中断点で再評価し、非表示資産の退避でも収まらない資産は取消・破棄して理由を報告する。

Mapが入力として保持する原データや`PrecomputedDrawingContent2D`は外部の共有所有である。2Dの実行資産は必要な入力参照を自身で保持し、Map側の所有権を破壊しない。`--drawing-cpu-bytes`で指定するMapの命令cache予算は、上記の2D資産cache予算とは区別する。

frame診断へ`CpuResidentBytes`、`CachedAssets`、`CachedPreparingAssets`、`CacheHits`、`CacheEvictions`、`PreparationBuilds`、`TotalUploadBytes`を追加した。`Complete`と`PendingGroups`は可視の要求について報告し、画面外の準備taskだけで可視frameを未完了にしない。

## 検証方法

GPU回帰では次の振る舞いを確認する。

- 内容を表示し、空の表示リストへ切り替えてもCPU・GPU保持量がともに残る。
- 元へ戻ると再準備、転送量の累計増分、公開数が0となり、画素が元画像と一致する。
- 複数の視点の派生結果が再利用され、同じhintでも実際の内容が変わった場合は新しく準備する。
- CPU、GPU、件数の各予算が同じ資産を退避し、退避後の復帰では改めて準備する。
- 進行中のtaskが表示範囲から外れても保持され、復帰時に同じ作業を再開する。
- 空の再投影clipによるクラッシュを再発させない。

実Mapでは`LUMYTE_MAP_CACHE_REVISIT=1`を指定して`--navigation-check <directory>`を実行する。960pxパンして別の領域を準備した後、保存したカメラへ戻す。復帰前後の準備開始数と転送量の累計が増えていないことを検査し、増えていたら診断を失敗にする。

cacheの退避が起こった場合や未保存の視点へ戻った場合は、対応する準備が必要になる。可視内容のGPU走査線処理そのものは各frameで実行し、描画済みのタイル画像をcacheへ保存する方式には変えていない。

## 実測結果

GPU7件とMap CPU95件、計102件が通った。実MapはRTX 4080 SUPER、Wgpu、1536×1152、Dense、日本語label、Map入力cache256MiB、2DのCPU・GPU各1GiBで検査した。

960pxパン後の復帰では、準備開始数と転送量の累計差分がともに0だった。復帰時のcache命中は73件で、77表示単位がすべて完成した。続いて128回の大きなパン、zoom 12／13／14、登録範囲外と復帰を完走した。

cacheを追加してもGPU走査線の既存の形状制限は継続する。非表示の旧要求の準備に`Path flattening exceeds the 65536 edge budget.`の履歴が残る場合もあり、現在の要求の失敗数と区別する。検証した最終視点はCompleteで、Pending／Failedは0だった。

成果物は`C:/src/Lumyte/artifacts/paired-2d-cache/verified-navigation`の状態JSONとPNG、`verified.log`、`verified.png`に保存した。`maps-live-profile/paired-cache-final-tests.log`に回帰結果を残した。
