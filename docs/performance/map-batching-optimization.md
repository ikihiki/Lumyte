# Mapの描画構成・文字Draw・GPU被覆処理の最適化

文字Draw、描画構成、フォントcontext、被覆保存形式、被覆生成dispatchの順で実装し、Mapで再計測した。GPU走査線はBuilderで交換できる描画部品のまま、MTSDFとUnicode範囲atlasの所有はText側に残している。

traceなしのABBA比較では、再パンのframe中央値は21.863→17.577ms、ズームは24.989→17.494msになった。静止は変更後1200frameすべて16.667ms以内だった。ただし初回パンの中央値は27.550→32.198msに悪化し、再パンも60fpsを常時維持できていない。以下はpresentation/vsyncを含まないoffscreen測定である。

## 実装した5段階

| 順序 | commit | 変更 |
| --- | --- | --- |
| 1 | `e47f83dd` | DXILの準備済み文字packetをpage単位のinstance描画へ変更 |
| 2 | `57ffd1ce` | lane・描画順の構成とpacket runの参照集合を保持 |
| 3 | `b7558c27` | Unicode範囲の輪郭取得で登録済みParley contextを再利用 |
| 4 | `06951c99` | 16bit被覆maskのパックとEmpty/Full/Edge領域の圧縮 |
| 5 | `296ce9e1` | 未完成の保持maskを複数assetからまとめてdispatch |

文字Drawは半透明、halo、複数atlas、clip、分数pan、zoom、順序変更について逐次Drawと画素が完全一致する。WGSLは従来経路を使う。診断用の `LUMYTE_PACKET_DRAW_MODE=Scalar` で逐次Drawへ戻せる。通常計測ではこの変数を未設定にした。

`CacheComponentSelection()` 使用時は、node順・内容・revisionが同じ間、laneと描画順を保持する。frameごとの配置は別に取得し、visibilityと呼出しごとの選択は毎回反映する。packetのbuffer/texture参照集合も同じrunなら保持する。追加metadataは既存の予約内に上限を持ち、過去のsnapshotや可変predicateの契約を維持する。

Parley contextは同じimmutable font snapshotを排他的に借りる。最大4 context、保持する入力font payloadは64MiB、256回の範囲取得で再作成する。この64MiBはnative/managed heap全体の実測量ではない。親engine破棄後もsourceは有効で、利用中のcontextを途中で破棄しない。Unicode32 scalar単位、固定セル、16byte key、path fallbackの方針は変えていない。

被覆は2画素の16bit情報を1つのuint32へ格納し、8×8領域のうち境界を含まない内外をFull/Emptyで表す。境界の4×4サンプルは維持する。形状ごとに独立したword領域を持ち、奇数幅で別形状のGPU書込みと競合しない。圧縮が不利ならdense Packed16へ戻す。CPU metadata、GPU mask、転送用bufferは同じ準備資産の寿命で予算へ計上する。

dispatch集約は未完成のpersistent maskだけが対象で、同じ交点数bucketをまとめる。出力領域が異なるassetを先に計算し、fill/stroke/resolveは元の描画順を維持する。tableとpacket bufferはGPU完了後に再利用し、使用中と完了済みの状態を分ける。optional予算やbinding/range制約で集約できない場合は従来経路へ戻す。共有scratchを使うassetは従来経路のままである。

検証中に見つかった既存の再準備時のFrame転送フラグ漏れも修正した。転送bufferのHostWrite公開と、共通root引数に合わせたVertex/Fragment read scopeも明示した。詳細は[被覆保存形式](map-packed-scanline-cache-20261212.md)と[dispatch集約](map-shared-scanline-dispatch-20261212.md)を参照。

## 比較条件と検証

RTX 4080 SUPER、Direct3D12、GpuScanline、MTSDF、Dense、Meiryo、1536×1020。診断APIでpan、大移動と復帰、再pan、zoomを注入した。静止600frame、zoom120frameを各runで測る。GPUの動作設定は変更していない。

計測用catalogを保存して各processへ読み込むharnessを `95393e24`、zoom標本数の設定を `8ed37a28` で追加した。変更前libraryは `6cbe13e4` 時点、変更後は `296ce9e1` 時点のsourceに対応する固定binaryである。全runで同一のSample DLLを使い、個々のlibraryのSHA256とビルド時ProductVersionをcapture metadataへ保存した。ProductVersionだけで今回の差分を判定しない。

- catalogは4096名、SHA256は `93C2115568C00CD25823357E55655BE5BBBB801420CBDB535C679020472566C1`。
- ABBAの全最終PNGは `382e49991f791fe896bc597ce650c095f97b66d76b1879dea53be36f797f7d2e` で一致。
- 全runの最終状態は328 labels、Ready/Desired 12/12、Map/Text/Glyph pending 0、path fallback 0、準備エラーなし。
- 静止、初回pan、再pan、zoomのLabels系列は4runで一致。ただし背景glyphの進行は異なり、大移動・復帰ではMapの公開時点も異なる。固定した命令列のreplayではない。

最終検証はMap CPU 118件、描画構成関連44件、Parley 131件、Scene GPU 17件が成功した。WGSL/SPIR-V/DXILのshader compileとmanaged Release compileも成功。CPU3件を含むscanline最終fixtureは20/20件成功で、上記件数と重複する。

GPUではraw DX12/Wgpuで複数bucket、穴、自己交差、半透明、stroke混在、clip、変換、低予算と再試行を確認した。独立した1fill/1bucketのValidationDeviceケースで、大→小waveのslot・未使用tail・寿命を両backendで検証した。既存のwhole-buffer hazard追跡では非重複rowの複数bucketや一部の連続attachment writeを表せないため、複雑な全描画がValidationDeviceを通過したという意味ではない。

## traceなしのABBA結果

変更前A1→変更後B1→変更後B2→変更前A2の順に別processで実行した。各variantを2回合算し、p50はmedian、p95は昇順配列の `floor((n-1)*0.95)` を使う。GPU timingはgraphics-session全体で、RendererのGPU完了待ち時間に含まれる。frame時間に加算しない。

| 区間 | 変更前 p50 / p95 (ms) | 変更後 p50 / p95 (ms) | 16.667ms超過：前→後 |
| --- | ---: | ---: | ---: |
| 静止・1200frame | 2.186 / 4.824 | 2.236 / 4.884 | 1→0 |
| 初回pan・120frame | 27.550 / 69.685 | 32.198 / 55.370 | 118→118 |
| 再pan・120frame | 21.863 / 43.138 | 17.577 / 32.664 | 115→69 |
| zoom・240frame | 24.989 / 53.140 | 17.494 / 44.919 | 232→134 |

| whole GPU | 変更前 p50 / p95 (ms) | 変更後 p50 / p95 (ms) |
| --- | ---: | ---: |
| 初回pan | 9.065 / 31.116 | 13.083 / 36.961 |
| 再pan | 9.456 / 28.627 | 7.545 / 20.021 |
| zoom | 9.190 / 10.129 | 6.251 / 7.443 |

再panの中央値は約19.6%、p95は約24.3%短縮した。初回panは中央値が約16.9%悪化する一方、p95は約20.5%短縮している。両変更後runの再pan・zoom中央値は、両変更前runより短かった。2runずつの実動作比較であり、OS/GPUスケジューリングと非同期公開を固定した試験ではない。

## 再取得した関数trace

`dotnet-trace` のsampled-thread-time、verbose GC、Map/RenderGraphの区間marker、packet/Parley診断を取得した。変更前1393、変更後1398frameで、イベント欠落0、未完了frame/stage marker 0。graphics-sessionのGPU記録は全frameと一対一、各frameの壁時計区間内で対応する。ABBAの1383/1372/1363/1398frameについても同じ検査を通した。

再panの平均値は次のとおり。関数sampleはinclusiveなthread時間換算であり、親子や並列workerを足してCPU総時間にしない。

| 指標 | 変更前 | 変更後 |
| --- | ---: | ---: |
| 2D宣言・部品準備の壁時計 | 5.318ms | 4.331ms |
| 資源準備＋GPU命令記録の壁時計 | 5.913ms | 3.911ms |
| `DrawingComponentSceneState2D.Append` sample換算 | 4.985ms | 4.154ms |
| `Direct3D12RenderEncoder.PrepareDraw` sample換算 | 1.828ms | 0.499ms |
| 描画側の推定managed確保/frame | 4.082MiB | 2.755MiB |
| Text workerの推定managed確保/frame | 2.046MiB | 0.456MiB |

資源準備・命令記録のstage 5と内側のstage 6はexclusive区間を合算した。`EnsureAllocation`を含むstage 6は変更後も約0.023ms/frameで、現在の主要時間ではない。GC停止との重なりは0.514→0.711ms/frameで、今回の全改善をGC短縮と説明することもできない。

変更後の再panでは平均2012 recordsを334 Drawに集約している。Parley診断は登録2回、再利用267回、回収1回。再pan内の登録は0回で、登録済みcontextから輪郭を供給した。

## 被覆保持とdispatch集約の実測

再panの保持batchは18→73、GPU maskは約63.66→21.18MiBになった。CPU metadata・転送buffer・管理情報・wave poolを含む予約は約63.74→34.38MiB。全73batchが保持され、pan・再pan・zoom中の被覆compute dispatchは0になった。再panのcache hitは平均17.70→71.78 batch/frameである。静止は外側の画像cacheを使うため、新たなscanline記録がなく、診断の0はcacheが空という意味ではない。

第4段階と最終版を別traceで比較すると、未完成batch数は次の各区間で一致し、dispatchが減った。

| 区間 | compute batch数 | 第4段階 dispatch | 最終 dispatch | 追加packet転送bytes |
| --- | ---: | ---: | ---: | ---: |
| warmup | 73 | 417 | 42 | 26688 |
| away | 33 | 190 | 24 | 11904 |
| return | 25 | 140 | 20 | 8960 |
| zoom-settled | 24 | 118 | 18 | 7552 |
| restored | 91 | 501 | 56 | 32064 |

wave poolは5個、予約666240 bytes。上記のpacket転送合計は87168 bytesで、pan・再pan・zoomでは0。集約の対象は初回準備や内容更新であり、すでにcomputeが0のpanをさらに高速化したという結果ではない。barrier数と各barrierのGPU費用は計測していない。

## 初回panの低クロックとの相関

ABBAとは別に、GPU区間timestampと `nvidia-smi` の200ms周期の読み取りを2runで取得した。scope計測自体の負荷があるため、ABBAの値へそのまま加算・代入しない。

| 初回panのGPU区間中央値 | 変更前 (ms) | 変更後 (ms) |
| --- | ---: | ---: |
| 全体 | 9.278 | 13.210 |
| scanline compute | 4.707 | 0 |
| stroke mask | 1.566 | 4.700 |
| 主に文字のpacket描画 | 1.747 | 4.671 |
| fill resolve | 0.538 | 1.468 |
| stroke resolve | 0.410 | 1.363 |

初回pan内のclock採取10点では、変更前はP8×2/P0×8、変更後はP8×2/P5×8だった。graphics clock中央値は2550→622.5MHz、memory clockは11501→810MHz。変更後は435→810→1275MHzへの上昇に伴って複数のgraphics区間が短縮し、末尾index 50–59のwhole GPU中央値は9.643→8.377msへ逆転した。buffer copy平均は0.0101→0.0078msで、データ転送の増加は観測されていない。

したがって圧縮resolveだけが遅くなったとは判断できず、低クロックとの相関が強い。clockは各frameの厳密な値ではなく、最寄り採取点との距離p95は約99ms。この別runの初回panでLabels/visibleが一致するのは37/60frameであり、因果は確定していない。全GPU区間和はwholeに一致し、droppedSectionsは0だった。

## 残る処理と保存先

静止には余裕ができているが、ドラッグ60fpsは未達である。初回panではGPUクロックの立ち上がりとgraphics処理を調べる必要がある。再panでは被覆computeを省略できても、文字Draw、stroke mask、fill/stroke resolve、CPUの2D宣言と命令記録が残る。通常のasync表示更新を維持したまま、固定配置のreplayやクロックを揃えた独立実験で次の変更を評価する余地がある。

集計・assembly hash・条件・検証結果は[保存したJSON](data/map-batching-optimization-20261212/summary.json)、使用した名前集合は[catalog](data/map-batching-optimization-20261212/catalog.json)に保存した。生データは `C:/src/Lumyte/artifacts/map-batching-optimization-20261212` にある。

- [最終nettrace](/C:/src/Lumyte/artifacts/map-batching-optimization-20261212/optimized-trace/map-mtsdf.nettrace)
- [最終Speedscope](/C:/src/Lumyte/artifacts/map-batching-optimization-20261212/optimized-trace/map-mtsdf.speedscope.json)
- [ABBA集計](/C:/src/Lumyte/artifacts/map-batching-optimization-20261212/abba-summary.json)
- [GPU区間とclockの集計](/C:/src/Lumyte/artifacts/map-batching-optimization-20261212/scopes-clock-analysis.json)

各runの `capture.json`、`frames/results.json`、`gpu.jsonl`、`coverage-cache.jsonl`を残し、元の計測値から再検算できる形にした。capture、ABBA、scope/clock採取、frame/trace集計のscriptも同artifactディレクトリに併存する。
