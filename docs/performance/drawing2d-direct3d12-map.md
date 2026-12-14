# GPU走査線のDirect3D12測定

最新の逐次準備・CPU/GPU資産cacheを使った反復計測は[2026-12-07の測定](drawing2d-direct3d12-latest.md)を参照。以下は一括描画の改善過程を記録したものである。

独自の`Lumyte.Graphics.Direct3D12`とwgpuを、同じ地図命令列で比較した。Direct3D12の選択adapterはDXGI index 0、NVIDIA GeForce RTX 4080 SUPER。WARP、debug layer、partial graphics programsは使用しない。Windows、Release、Agility SDK 1.620.1、1536×1152、Dense、日本語、面と文字はGpuScanline、道路・haloはGpuPatches。行ブロック実験は無効。

## 入力と測定範囲

診断APIで地図をドラッグし、静止6・パン6・ズーム6のDrawListを一度採取する。同じ不変な18入力を両backendへ渡し、各backendを2run測る。表の範囲は2runの区間平均の最小・最大であり、frameごとの最小・最大やp95ではない。各runは全入力をwarm-upしてから採取する。ただし倍率variantと保持予算によるcache再構築は区間内にも残る。

CPU計測ではGPU timestampを無効にする。GPU計測は別processとし、CPU計測は309 label、GPU計測は324 labelだった。名前catalogの到着順が違うため、CPU測定とGPU測定の二つのprocess間では同一入力としない。各process内のwgpu／Direct3D12には同じ入力を使用した。

画面外のrendererを測っており、UIの再記録・入力配送・windowのpresentは含めない。`FrameMilliseconds`はrenderer内で集計する時間であり、最後のcommand buffer破棄なども含むアプリ全体のwall時間やDesktopのFPSではない。以前のライブ画面の22.4 msとは測定範囲が異なる。提出・完了待ちはGPU時間そのものでもCPU実計算時間でもない。

## CPU側の結果

単位はms。静止の2D準備は両backendとも0.001 ms未満。

| 工程 | 区間 | wgpu | Direct3D12 |
| --- | --- | ---: | ---: |
| 2D準備 | パン | 41.70–42.41 | 46.29–53.38 |
| 2D準備 | ズーム | 144.99–152.66 | 147.50–153.90 |
| GPU命令記録 | 静止 | 5.42–6.28 | 21.85–29.31 |
| GPU命令記録 | パン | 6.59–6.75 | 22.02–25.72 |
| GPU命令記録 | ズーム | 5.56–7.73 | 14.45–14.64 |
| 提出・完了待ち | 静止 | 13.53–13.79 | 19.01–32.19 |
| 提出・完了待ち | パン | 12.97–13.99 | 17.40–22.42 |
| 提出・完了待ち | ズーム | 9.24–11.41 | 13.45–14.99 |
| renderer内frame | 静止 | 18.96–20.09 | 43.21–63.87 |
| renderer内frame | パン | 61.99–62.46 | 93.15–98.92 |
| renderer内frame | ズーム | 164.16–167.48 | 177.88–185.73 |

パン全体の準備にはcache再構築と長いframeが含まれる。静止時は2D準備が省かれているため、Direct3D12の命令記録に残る差が特に明確である。現時点では独自Direct3D12へ切り替えるだけで高速になる結果ではない。

## 実GPU時間

| 区間 | wgpuのpass合計 ms | Direct3D12のcommand buffer全体 ms |
| --- | ---: | ---: |
| 静止 | 11.27–25.77 | 24.92–26.82 |
| パン | 12.65–17.92 | 21.99–23.57 |
| ズーム | 8.34–10.57 | 15.33–16.29 |

Direct3D12はqueueのtimestamp frequencyを使い、command listの先頭・末尾の差を実際のfence完了後に読む。GPU上のcopy・barrier・pass間処理も含む。wgpuは既存のpass内timestampの合計であり、直接の速度比にはしない。run間の変動も大きいため、特定のshaderだけが差の原因とは断定しない。Direct3D12のGPU処理だけでも静止時に16.67 msを超えている。

## 測定前に必要だった修正

元のDirect3D12経路ではDenseの最初のframeがdescriptor heap生成中の`E_OUTOFMEMORY`で失敗し、元の状態のDense性能値は得られなかった。描画ごとに256 resource／16 samplerの独立したshader-visible heapを作っていたためである。

bindingのdescriptor blockをcommand buffer内のpageから割り当てるよう修正した。1pageは128 block、resource heap 32,768 descriptor、sampler heap 2,048 descriptor。各描画は異なる領域を使い、登録の置換で過去の描画を上書きしない。既存のbindingがpageのComPtrを持ち、command bufferのGPU使用が終わって破棄されるまで保持する。frame間で領域を上書きするringや、table間のbinding内容cacheは追加しない。上の数値はこの修正後の値である。

比較用CPU走査線のstrip描画にも二つの互換性修正を行った。vertex／fragmentが同じ入出力structを使ってDXILのsignature配置を揃え、データの先頭をroot引数の`First`として明示する。非zeroのdraw開始instanceへ依存せず、wgpu・Direct3D12で同じstripを読む。SparseStripsも同じ内部引数を使用する。形状、描画順、塗り規則、16 sampleは変更しない。

## 検証と残る費用

固定シーン3条件×4frameのDirect3D12画素検査12件、実地図のCPU計測16件・GPU計測16件は、それぞれのCPU走査線参照に対して1/16 sampleの許容値以内で合格した。さらにCPU／GPU測定それぞれの初期画面と参照画像をbackend間で比較し、4件すべて全画素が完全一致した。結果は各比較ディレクトリの`cross-backend-pixels.json`に保存した。

Direct3D12のCPU／nativeテスト73件が合格した。258 dispatchで複数のpage境界を越え、source bufferを交互に置換し、tableを破棄してから提出しても全出力が元の値になることを確認した。timestampは転送内容を変えず、複数回のWaitでも一度だけ出力し、無効時には追加出力しない。Maps CPU／GPU回帰118件も合格。Release buildは警告・エラー0。

命令記録には、各binding blockのnull descriptor初期化・登録descriptorの書込み、pass用RTV heap、状態検証、pipeline選択が残る。page化で枯渇は解消したが、これらの再利用は別の改善対象である。今回の測定では工程ごとの時間配分はまだ分離していない。CPU記録とGPU側のheap切替・pass構成の双方を次の調査対象とする。

## 再現とartifact

```powershell
$env:LUMYTE_FILL_BACKEND = 'Compare'
$env:LUMYTE_FILL_METHOD = 'GpuScanline'
$env:LUMYTE_FILL_GPU_TIMINGS = '0'
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/maps/README.md#workflow headless --openfreemap --font C:/Windows/Fonts/NotoSansJP-VF.ttf --map-detail Dense --drawing-content-profile C:/path/to/warm.json --fill-map-comparison C:/path/to/comparison
```

CPU測定後に別processで`LUMYTE_FILL_GPU_TIMINGS=1`を指定する。Direct3D12だけを測る場合は`LUMYTE_FILL_BACKEND=Direct3D12`とする。`LUMYTE_D3D12_ADAPTER_INDEX`でadapter番号を指定できる。診断用の`LUMYTE_FILL_DIAGNOSTICS=1`はdebug layerとfirst-chanceログを有効にするため、性能計測では使わない。

作業用artifactは`d3d12-map-cpu-compare/{Wgpu,Direct3D12}/results.json`、`d3d12-map-gpu-compare/{Wgpu,Direct3D12}/results.json`と各JSONL。入力件数は両ディレクトリの`inputs.json`、画像は同じ配下のPNGに保存した。実行ログ・nativeテスト・回帰テストは`maps-live-profile/d3d12-*`に保存した。Desktop接続自体は引き続きwgpuであり、この環境変数は通常画面のbackendを切り替えない。

## ArgumentTableによるdescriptor保持への変更

上記のcommand buffer内page化はOOM解消時点の暫定実装である。この段階ではArgumentTableの登録世代がdescriptor blockと登録snapshotを保持し、変更がない描画ではどちらも再構築しない。同じresource・範囲・accessの再登録では世代を変更しない。物理heapはdeviceのpage poolで共有し、table間でも空いたblockを再利用する。現行tableと記録済みcommand bufferの最後の参照が解放されるまで、古い世代のblockは書き換えない。command bufferの破棄はGPU完了後に行う。

静止時にも6個/frame残っていたtable生成は、strokeの共通描画へ渡すUI命令を一時的なPreparedDraw2Dとして毎回準備していたためである。この経路を既存のDrawingScene2D／PreparedDrawingFrame2Dに接続した。同じ命令列のsceneを保持し、内容変更時だけrevisionを更新する。submission完了、command buffer破棄、retained frameのRetireの順で参照を解放する。

frame data bufferも必要量に余裕を持つ容量で保持し、geometry側の拡張だけでは作り直さない。これにより不要なresource変更とArgumentTableの再作成を減らす。対象の内容や必要容量が実際に変わるパン・ズームでは、必要な更新を引き続き行う。

Direct3D12のCPU／nativeテスト75件とMaps CPU／GPU回帰118件が合格した。tableを変更・破棄しても複数commandの古い世代が残ること、最後のcommand解放後のblock再利用、258 dispatchでpage境界を越える実行、保持された借用resourceの破棄検出を含む。Release buildは警告・エラー0。

### 保持後のCPU測定

Dense、1536×1152、初期324 labels。同一processで取得した18命令列をwgpu／Direct3D12に渡し、各backendを2周した。timestampは無効。各セルは各周6frameの平均の範囲で、単位はms。

| 工程 | 区間 | wgpu | Direct3D12 |
| --- | --- | ---: | ---: |
| GPU命令記録 | 静止 | 5.66–5.96 | 1.06–1.17 |
| GPU命令記録 | パン | 6.78–7.05 | 7.00–7.09 |
| GPU命令記録 | ズーム | 6.04–17.21 | 6.72–7.29 |
| 2D準備 | パン | 48.97–57.99 | 63.54–64.29 |
| 2D準備 | ズーム | 143.84–148.50 | 139.81–165.33 |
| renderer内frame | 静止 | 19.46–19.89 | 6.88–11.84 |
| renderer内frame | パン | 71.00–79.37 | 77.49–82.53 |
| renderer内frame | ズーム | 162.88–177.46 | 154.61–179.44 |

Direct3D12の静止6frameでは、両周ともTablesCreated、TablesDisposed、RegistrationsWritten、SnapshotsBuilt、BindingsBuilt、HeapPagesの増分がすべて0。パン6frameでは38 table、ズーム6frameでは48 tableの生成が残る。共通描画の内容変更や容量拡張など、動的な準備の再利用には改善余地がある。heap page追加はパン0、ズームは第1周に1page、第2周は0だった。

CPU／GPU時間を分離するため、全frameの前後にinternal統計を読み、`argumentStatisticsBefore`／`argumentStatistics`へ保存する。統計読出しはRenderCore計時の外側。古い309 labelsの測定とは入力と実行processが異なるため、厳密な速度比としては扱わない。静止時の命令記録は改善したが、パン・ズームではCPU準備が大きく、60fpsを維持する結果にはなっていない。

CPU artifactは`d3d12-table-retained-cpu-compare/{Wgpu,Direct3D12}/results.json`。両backendとも画素検査16件を通過した。

### 保持後のGPU測定

別processでtimestampを有効にした結果。初期324 labels、各周6frame平均の範囲、単位はms。

| 区間 | wgpuのpass合計 | Direct3D12のcommand buffer全体 |
| --- | ---: | ---: |
| 静止 | 16.64–25.57 | 5.49–14.61 |
| パン | 10.90–16.15 | 6.60–16.98 |
| ズーム | 6.89–9.81 | 7.04–12.61 |

GPU値はrun間で大きく変動し、backend間の計測範囲も異なるため、速度比の根拠にはしない。CPU計測と別実行であり、CPU表へ加算しない。両backendの画素検査16件も合格した。artifactは`d3d12-table-retained-gpu-compare`配下の`results.json`と各JSONL。

## descriptor直接更新への変更

その後、登録内容の変更でも別のblockを作らず、tableに紐づく既存slotを常に直接更新する方式へ変更した。上の「ArgumentTableによるdescriptor保持への変更」以降のCPU／GPU表は、不変世代を保持していた段階の値である。現在の実装では古いcommandへ更新前のdescriptorを保存せず、GPU使用中の上書きについて待機や退避を行わない。共有heapのpage構成とtableごとのblock割当は保持する。

Direct3D12の75件、検証層の131件、関連するGraphics回帰55件が合格した。検証層では記録済み・実行中のtableへの上書きとRelease、失効参照の使用をTraceの警告とし、更新や提出を拒否しない。完了後には上書き警告が消える。実機テストでは使用中のslotへ意図的に上書きせず、安全な更新順序で同じbindingが新しい値を読むこと、258 tableがpage境界を越えて独立することを確認した。

直接更新版を別processのDense地図で測定した。1536×1152、初期324 labels、Direct3D12だけを2周、各区間6frame。timestampは無効。静止のCPU命令記録は1.12–1.18 ms、パン7.57–8.89 ms、ズーム7.06–10.62 msだった。静止時のtable・binding・page追加は0。パンは38 table／38 binding、ズームは48 table／48 bindingで、既存tableの更新による追加bindingは発生しない。page追加はパン0、ズームは第1周1・第2周0。新しいtable自体の作成を減らす改善は別に残る。

提出・完了待ちは静止区間の周平均で5.58–19.45 msと変動したため、前段の別processとの速度比は示さない。CPU準備はパン44.07–57.06 ms、ズーム156.39–160.53 msであり、動的操作の60fps維持には引き続き準備側の改善が必要。画素検査8件を通過し、`d3d12-direct-update-map/results.json`へ結果を保存した。実行・検証ログは`maps-live-profile/d3d12-direct-update-*`。

## CPU準備の追加改善

直前frameのstroke形状・領域索引の引継ぎ、GPU bufferの保持、走査線cacheの部分退役を追加した。同一入力の無効・有効・有効・無効比較と、初回準備を含む結果は[CPU準備の測定](drawing2d-cpu-preparation.md)を参照。上の別processの測定へ単純な速度比を適用しない。
