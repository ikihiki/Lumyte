# Mapの保持済み描画準備の最適化

最新の5段階の改善と同一catalogのABBA比較は[描画構成・文字Draw・GPU被覆処理の最適化](map-batching-optimization.md)を参照。以下はその前段階の測定記録。

[Map解析非同期化後のトレース](map-asynchronous-scene-trace.md)で残っていたScene借用、2D部品選択、Direct3D12のdraw準備、MTSDF生成の一時確保を改善した。GPU走査線には、完了した被覆計算を描画資産とともに保持する経路を追加した。Map解析を別workerで行う構造と、Text側がMTSDFを管理して2D命令を渡す構造は維持している。

変更は次の4 commitに分かれる。主比較の変更後runtimeは `7c968c6e` のビルドを固定したもの。追加coverage A/Bは計測harnessだけを変更した `83901d88` で、libraryは同一。

- `0730f2d9`：Direct3D12のpipeline keyとresource validationを再利用。
- `4f59bf21`：Sceneの配置・clip・選択情報を再利用。
- `1997108a`：MTSDFの距離問い合わせ用作業領域を再利用。
- `7c968c6e`：GPU走査線の完了済みcoverageを保持。

## CPU準備で変えた部分

Direct3D12では、pipeline variantの検索に使うJSON・文字列を構造化した値のkeyへ置き換えた。shader resourceの検証はArgumentTableの登録snapshotとdeviceのresource versionが変わらなければ再利用する。bufferのmap/unmap、resourceのdisposeではversionを進め、surface frameを含むbindingは省略対象にしない。検証自体やdescriptorの直接更新という契約は維持する。

Sceneの通常の `Borrow()` は、nodeがすでに持つ画像・packetのleaseを利用し、参照graphの再探索を行わない。借用中はSceneの編集を禁止し、Sceneをdisposeしても最後の借用が終わるまでnode資産を解放しない。独立した `CaptureSnapshot()` とGPU準備側のleaseは引き続き資産を保持する。

viewportのboundsが同一なら更新を省略し、空間indexと可視候補の無効化をviewport単位にした。topologyが変わらない更新では配置配列を使い回し、viewportの共通clipを共有する。snapshotは配置metadataをコピーし、共有するclipは不変なので、後続のpanやresizeで過去のsnapshotが変わることはない。

`DrawingPipelineBuilder2D.CacheComponentSelection()` は、同じnode・内容revisionに対する描画部品の選択と出現順を既存の `CachedRun` に保持する。追加の独立cacheや予算予約は作らない。既定は無効であり、選択predicateが不変の命令属性だけを見る場合に明示的に有効化する。外部の可変状態を見るpredicateは既定の毎回評価を使う。内容変更、node削除、Scene切替時に既存資産とともに無効化し、painter orderと非表示nodeの保持を維持する。Mapの固定された選択規則では有効化した。

MTSDF生成では、contour selector・重なり判定用combinerを1枚の画像の生成中に再利用する。contourの向きとboundsを事前計算し、固定長の方程式・補間用一時領域にはstack spanを使う。可変の作業領域は生成呼び出しごとに所有し、worker間では共有しない。Unicodeの連続範囲を単位とするatlas配置、文字の正規化、pathへのfallback方針は変更していない。実装の由来と数値一致条件は[作業領域の説明](../../src/Graphics/Lumyte.Graphics.Text/DistanceFields/Managed/README.md)に記録した。

## GPU coverageの保持と予算

GPU走査線は、初回に計算したローカルな被覆maskをGPU完了後に再利用可能とする。対応する準備済み内容が有効な間は、配置だけの変更に同じmaskを使い、画面へのresolveを実行する。内容・clip・必要な精度などが変わり、準備資産の再作成が必要ならmaskも作り直す。CPU metadataとGPU maskは同じ資産の寿命で管理し、片側だけを残さない。

標準の `DrawingPipelineComponents2D.GpuScanline` と従来のtiling overloadでは、この追加cacheの予算は0のまま。利用側が `CreateGpuScanline(long maxCachedCoverageBytes, DrawingTilingOptions2D? tiling = null)` で明示的に指定する。上限はcomponentごとに64MiBで、maskと管理情報を既存のsession resident予算にも計上する。Mapは64MiBを指定し、session全体の上限は従来の2GiBを使う。今回の計測では画面タイル分割を無効にしている。

同じscanline admissionでは、可視要求すべての必須準備を予約してから追加cacheを予約する。追加分が収まらなければ従来のscratch経路を使う。前frameのcoverage付き資産が新しい必須準備を圧迫した場合は、命令記録前に対象資産のCPU/GPU両方を解放し、coverageを追加せずに再準備する。

この救済はscanline内の準備が対象で、session全体を巻き戻して再実行する契約ではない。他の描画部品やgraph資源にも十分な予算を確保する必要がある。汎用sessionの宣言・準備callbackには再実行可能性の契約がなく、既存のresetはhistoryも消すため、自動replayは追加していない。追加cacheを使わない既定APIの挙動は維持する。

## 検証と単体測定

変更に対応する検証結果は次のとおり。Map全体の速度改善率を示す件数ではない。

- Direct3D12：20件成功、previewを必要とする1件をskip。keyの同一性・相違とresource検証の無効化を確認。
- Scene/2D準備：83件成功。snapshot、複数borrow、非同期公開、画像・packetの寿命、配置順、選択cacheの予算、部分的な準備失敗後の再試行を確認。
- Text：41件成功。穴・重なり・曲線・輪郭反転・並列生成を含めて既存生成器との一致を確認。
- Map CPU：115件成功。
- GPU実機：13件成功。coverage再利用、予算、描画結果の回帰を確認。

[MTSDF単体測定JSON](/C:/src/Lumyte/artifacts/map-overall-optimization-20261212/text-microbench/results.json)では、6種類の合成形状について平均生成時間が約6〜26%短縮し、managed確保量は約99.4%減少した。各形状のfloat出力は参照実装と完全一致した。warmup 4回、計測24回、実行順を交互にし、traceや並行buildなしで測定した結果である。bitmap/configの確保を含み、shape構築・edge coloring・sign correctionを含まない同期生成の単体測定であり、Mapのframe時間やGPU性能の改善率には置き換えられない。

## Map全体の測定方法

RTX 4080 SUPER、Direct3D12、GPU走査線、MTSDF、Dense、Meiryo、1536×1020 offscreenで比較する。headless sampleの診断APIから同じpan・zoomを注入し、マウスは操作しない。静止区間は600frame。presentation・vsyncは測定に含まない。

最適化前後の固定binaryでtraceを採取し、別途、最適化前のtraceなし測定と、最適化後の同一catalogでのcoverage A/Bを採取した。baselineは旧 `b908f01d` レポートに使われたruntimeを保存したもの。各runのsource revision、assembly hash、設定はcapture metadataに保存する。traceの有無を跨いだ差を実装の改善率として扱わない。

関数・GCの採取は `dotnet-trace` の `dotnet-sampled-thread-time,gc-verbose` とMap／RenderGraphのEventSourceを使う。stackからMap所有側、Scene借用、Map worker、Text worker、描画側を分類し、同じ時間帯に動いた別workerを描画threadの処理時間に含めない。sample換算時間は厳密な関数壁時計時間ではなく、inclusiveな親子の値を加算しない。

frame結果のMap時間は `map.Advance()`、`drawing.Update()`、`drawing.Scene.Borrow()` を含む。Renderer時間にはCPU準備・命令記録・提出・GPU完了待ちが含まれる。GPUのwhole-command-buffer時間とGC停止との重なりは壁時計の内数であり、別に加算しない。GPU記録は `graphics-session` の件数・順序・完了timestampをframeに対応させ、Text転送などの補助submissionを分離する。

比較ではLabels、Ready/Desired、Map・Text・glyphのpendingも確認する。非同期準備の進み方によって描画量が変わるため、異なる描画量のrunを無条件に同一負荷とみなさない。Map全体のframe時間とtrace内訳は、この条件で採取したデータから評価する。

採取・解析artifactは `C:/src/Lumyte/artifacts/map-overall-optimization-20261212` に保存する。capture script、runごとのmetadata、frame JSON、GPU timing、生trace、集計JSONを併存させ、計測条件と集計を追跡できる形にする。

別プロセスのtraceで最終ラベル数が異なる点には、sampleの名前catalogの取得順依存がある。`OnlineMapResourceStage` はtileのdecode完了後に名前を通知し、`OnlineLabelCatalog.Observe()` は到着順に採用した `(Layer, Name)` の合計が4096に達すると以後を受理しない。両runは4096名へ到達しているが、並列取得順によって採用集合は変わり得る。catalogにない名前はMapの候補選択時に除外されるため、これはMTSDF生成後の描画脱落とは別の段階である。既存runには採用名集合のhashがなく、この不定性だけが件数差の原因と一意には確定できない。

coverageだけを比較する追加harnessでは、`LUMYTE_SCANLINE_COVERAGE_CACHE_BYTES=Compare` を指定する。同一プロセス・同一MapSessionのcatalogをfreezeし、`CoverageOff`（0）→`CoverageOn`（64MiB）の順に、Mtsdf・Lightweight・Builder・GpuScanlineを固定して実行する。採用名をLayer、Nameの順でordinal sortしたfingerprintを `fixture.json` に保存し、catalog採用方針自体は変更しない。各modeの結果は `CoverageOff/frames` と `CoverageOn/frames`、GPU/cache診断は各mode直下へ分離する。実際の比較ではcatalogだけでなく、両modeのラベル数と最終画像も照合する。

## 再取得したtraceの結果

baselineは1,351 frame、変更後は1,333 frameを採取した。両方ともEventPipeの欠落0、未完了frame/stage marker 0、GPU記録の欠測・重複対応0だった。最終状態はReady/Desired 12/12、Map・Text・glyph pending 0、path fallback 0、準備エラーなし。

以下は**trace有効の別プロセス測定**。最終ラベル数が329→304、再パンのラベル範囲が329–357→301–317なので、同一描画量に対する改善率にはしない。Map/Parleyのassembly hashは一致し、変更はDirect3D12・Drawing2D・RenderGraph・Text・sample。タイミングの値は変化した描画量とtraceの負荷を含む。

| 区間 | 変更前 p50 / p95 (ms) | 変更後 p50 / p95 (ms) |
| --- | ---: | ---: |
| 静止 Frame | 3.647 / 5.556 | 2.155 / 4.407 |
| 再パン Frame | 52.271 / 72.266 | 24.215 / 41.772 |
| 再パン Map更新＋Scene借用 | 3.791 / 8.333 | 0.944 / 1.958 |
| 再パン whole GPU | 27.784 / 49.921 | 10.749 / 26.446 |

再パン60 frameのEventSource区間平均は次のとおり。資源準備・命令記録はstage 5と、その内側のstage 6を二重計上せず合算した値。GPU時間は提出・待機区間と重なるため、この表に加算しない。

| 壁時計区間 | 変更前 (ms/frame) | 変更後 (ms/frame) |
| --- | ---: | ---: |
| Renderer前（Map更新・借用など） | 5.570 | 1.515 |
| 2D宣言・部品準備 | 6.450 | 4.401 |
| RenderGraph compile | 0.405 | 0.397 |
| 資源準備・GPU命令記録 | 9.912 | 5.253 |
| 提出・GPU完了待ちなど | 31.406 | 15.215 |
| GC停止との重なり（上記の内数） | 3.757 | 0.496 |

関数sampleでも、変更箇所に対応する減少を確認できる。次の値はinclusiveなsample換算ms/frameであり、親子を加算したCPU総時間ではない。

| 関数 | 変更前 | 変更後 |
| --- | ---: | ---: |
| `DrawingScene2D.Borrow` | 2.659 | 0.233 |
| `DrawingComponentSceneState2D.Append` | 5.984 | 4.421 |
| `RenderEncoder.PrepareDraw` | 3.756 | 1.296 |
| `ValidateResources`（PrepareDrawの内側） | 1.629 | 0.465 |

AllocationTickから求めた再パン中の推定managed確保量は次のとおり。並列workerの量を描画threadの実行時間と混同しない。

| 実行元 | 変更前 (MiB/frame) | 変更後 (MiB/frame) |
| --- | ---: | ---: |
| Text MTSDF worker | 55.521 | 1.678 |
| 描画側 | 8.352 | 3.858 |
| Scene借用 | 2.335 | 0.454 |
| Map所有側 | 0.452 | 0.265 |
| Map解析worker | 0.207 | 0.196 |

## 同一catalogでのcoverage比較

traceなし、cache診断ありでCoverageOff→CoverageOnを1回実行した。catalog SHA256は `91FF8E2B1F1C0EC6E00C334894572294A0ED31E9B9FA89F0F06114FDB89847B1`、静止時と最終状態は両方306 labels、再パンは両方306–326 labels。最終PNGのSHA256も `c06cad2451d68ffd62512351829cc1242363c6c0534787a2c2ee8d6fc6ab4c94` で完全一致した。最終pendingはすべて0、エラーなし。GPU記録はそれぞれ1,350 / 1,400 frameと一対一で対応した。

| 指標 | coverage 0 p50 / p95 (ms) | coverage 64MiB p50 / p95 (ms) |
| --- | ---: | ---: |
| 静止 Frame | 1.900 / 3.570 | 2.005 / 3.134 |
| パン Frame | 26.099 / 87.062 | 24.145 / 42.890 |
| 再パン Frame | 21.685 / 37.648 | 20.923 / 29.826 |
| 再パン Map更新＋Scene借用 | 0.927 / 1.694 | 0.792 / 1.738 |
| 再パン whole GPU | 9.588 / 22.952 | 9.119 / 17.960 |
| ズーム Frame（12 frame） | 21.580 / 34.287 | 28.529 / 39.093 |
| ズーム whole GPU | 9.576 / 9.633 | 8.392 / 8.410 |

再パンのcompute dispatchは平均410.05→325.48回/frame、compute batchは71.78→54.08、coverage hitは17.70 batch/frameだった。保持量は単一stateで最大66,833,496 bytes（約63.74MiB）、18 batchに達し、64MiB予算の大部分を使っている。静止区間では既存の外側のraster cacheが使われ、scanlineの新規実行記録は0、whole GPU中央値は両方0.173msだった。静止区間の診断値0はcacheが空であることを意味しない。

coverageによって繰り返しpanのcomputeを省略できたが、効果は残るresolveや文字描画まで省略するものではない。ズームではGPU時間が減った一方、frame壁時計は悪化した。実行順は固定で、Mapの非同期公開時点・初回取得・OSスケジューリングを揃えた固定命令replayではなく、ズームの標本数も12と少ないため、全操作の改善やこの差の原因は断定しない。coverage以外の実装は同じであり、前節の全変更の効果とは分けて扱う。

coverage有効時、静止600 frameのうち599 frameは16.667ms以内、最大は16.790msだった。通常の静止描画には余裕があるが、presentation/vsyncを含む実画面での完全な60fps保証ではない。再パンの中央値20.923ms・p95 29.826msは16.667msを超えており、パン60fpsは未達。

## 次に残る処理

1. 描画部品の `DrawingComponentSceneState2D.Append` とframeごとの配列作成。変更後のtraceでもsample換算4.421ms/frameが残り、Scene entry配列が約0.683MiB/frame、packet run配列が約0.405MiB/frameを占める。選択cacheに加え、描画laneへの配置参照配列も再利用する余地がある。
2. coverageの予算効率と残るGPU処理。再パンでも約325 dispatch/frameが残り、64MiBで保持できたのは18 batchだった。大きいmaskをそのまま持つため、保持対象の選択、疎な領域の圧縮・分割を次の候補にする。今回のGPU計測はwhole bufferで、残りをshader別の実行時間へはまだ分解していない。
3. Text workerのfont再登録。画素ごとの一時確保を除いた後は、`ParleyUnicodeGlyphSource2D.LoadRange`→`ParleyTextEngine2D.AddFont` のbyte配列が推定1.210MiB/frameを占める。workerごとのfont/輪郭供給contextを保持できれば、範囲生成ごとのコピーを減らせる可能性がある。

`EnsureAllocation` を含むstage 6は再パン平均0.012msなので、現在はGPU buffer再確保を最優先にする根拠はない。

集計値・assembly hash・検証済み相関・MTSDF単体結果は[保存した集計JSON](data/map-retained-preparation-optimization-20261212/summary.json)を参照。生データは[変更後nettrace](/C:/src/Lumyte/artifacts/map-overall-optimization-20261212/optimized-trace/map-mtsdf.nettrace)、[Speedscope](/C:/src/Lumyte/artifacts/map-overall-optimization-20261212/optimized-trace/map-mtsdf.speedscope.json)、[coverage比較のfixture](/C:/src/Lumyte/artifacts/map-overall-optimization-20261212/cache-comparison/fixture.json)に保存した。
