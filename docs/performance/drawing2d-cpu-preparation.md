# GPU走査線のCPU準備を保持して再利用する

GPU走査線とGpuPatchesの組合せについて、CPU準備の再構築範囲と資源の再利用を改善した。描画方式、16 sample、塗り規則、曲線の分割精度、painter orderは維持する。Direct3D12のdescriptor直接更新と組み合わせる。

## 変更内容

strokeは形状ごとのローカルデータと領域索引を保持する。keyはPath、stroke style、線形変換、描画方式、領域分割の有無とし、平行移動と色は含めない。同じ線形変換で描画群が変わった場合は、前のframeが持つ形状データと領域索引をそのまま登録する。形状追加が一部にあっても、未変更の形状を作り直さない。

直前frameから借用する参照索引の課金量はfill rendererで共有する128 MiB、単独stroke rendererは8 MiBまで。索引を準備した後、最大63件（大きな入力では約32件）のsampleで新しい入力との適合を調べる。半数未満なら索引を先に解放し、必要な形状を通常の経路で構築する。適合する場合は変更のない形状を引き継ぎ、新しい形状だけを構築する。索引は準備後に解放し、古いframeや倍率ごとのsnapshotを蓄積しない。倍率違いのsnapshot保持は測定で不利だったため、現在のviewに合う直前frameの再利用を優先する。倍率の量子化や曲線の分割精度変更は行わない。

strokeのGPU bufferは容量内なら更新して保持し、拡張時に25%の余裕を持たせる。bufferが置き換わらない限り、それを指すArgumentTableも無効化しない。領域索引の構築順序とprimitive集合は維持する。

走査線cacheは保持予算超過時の全消去をやめる。次の入力のPathと線形変換を調べ、必要なentryを優先し、残りは古いentryから退役させる。残したedgeと行候補を詰め直し、行候補内のedge indexも移す。GPUへは詰め直したデータを転送する。実験用の行block templateは古い行のaddressを持つため再構築するが、行候補自体は保持する。輪郭の再平坦化や候補edgeの再検索を全件やり直す処理を減らす。

走査線の退役開始値はCPUの管理上の保持量128 MiB、packed data 32 MiBのまま。必要なentryを優先した後、開始値の75%まで減らす。既存のframe内上限も維持する。保持量はsourceと現在frameが持つ参照や一時領域を含むprocess全体のRAM上限ではない。

## 比較方法

実地図の静止6・パン6・ズーム6の同じDrawListを一度取得する。新しいCPU保持を無効・有効・有効・無効の順に実行し、各rendererは最初に全18入力を準備する。`warmup`にはその初回準備、`measured`には再利用を含む次の18入力を記録する。CPU準備比較ではtimestampを無効にし、提出・完了待ちをCPU実計算時間へ加えない。

```powershell
$env:LUMYTE_FILL_BACKEND = 'Direct3D12'
$env:LUMYTE_FILL_METHOD = 'GpuScanline'
$env:LUMYTE_FILL_GPU_TIMINGS = '0'
$env:LUMYTE_FILL_CPU_PREPARATION_COMPARE = '1'
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/maps/README.md#workflow headless --openfreemap --font C:/Windows/Fonts/NotoSansJP-VF.ttf --map-detail Dense --drawing-content-profile C:/path/to/warm.json --fill-map-comparison C:/path/to/comparison
```

この比較の無効側は、shape保持・geometry buffer保持・走査線の部分退役を無効にする内部経路である。過去の別processとの速度比を求める方法ではない。Map側の入力収集、ラベル配置、windowのpresentを含まない。

追加した計数は`StrokeShapeHits`、`StrokeShapeBuilds`、`StrokeShapeCpuBytes`、`StrokeRegionBuilds`、`ScanlineEvictions`、`ScanlineCompactions`。`StrokeShapeCpuBytes`は準備中の借用参照の最大課金量で、配列の複製量でも、準備後に追加保持する量でもない。`StrokeShapeBuilds`と`StrokeRegionBuilds`にはcacheを通さなかった構築も含む。

## 検証

ローカル形状の幅・倍率・styleの依存、直前frameからのデータの引継ぎ、借用予算、必要なentryの優先退役、行候補のedge index移動、行blockの再生成をunit testで確認する。MapsのGPU回帰では複数の描画方式、clip、幅、倍率、paint変更、保持の切替を確認する。

## 実地図の結果

Windows、RTX 4080 SUPER、Direct3D12、Release、1536×1152、Dense、初期324 labels。最終構成のartifactは`cpu-preparation-borrow-d3d12-abba/results.json`。無効2run・有効2runそれぞれ12frameを平均した値で、単位はms。各runの区間平均の範囲も併記する。timestampは無効。

| 区間のCPU準備 | 無効の平均（run平均の範囲） | 有効の平均（run平均の範囲） |
| --- | ---: | ---: |
| パン | 57.62（55.27–59.97） | 33.77（24.17–43.36） |
| ズーム | 161.62（158.98–164.26） | 152.67（148.01–157.33） |

パンは約41%、ズームは約6%の短縮。パン6frameのstroke構築は14,203件から2,851件となり、11,352件のローカルデータと領域索引を引き継いだ。倍率違いのズームでは120,623件のstroke構築が各runに残る。ズームを高速化する結果は限定的で、動的操作の60fps維持には達していない。run内にも長いframeが残るため、平均の改善を最悪frameの改善としては扱わない。

2D unit test 529件、Maps CPU／GPU回帰118件が合格。比較4run×4frameの実地図画素検査16件も、独立したCPU走査線参照の許容値以内で合格した。Release buildは警告・エラー0。ログは`maps-live-profile/cpu-preparation-unit-tests.log`、`cpu-preparation-maps-tests.log`、`cpu-preparation-build.log`、`cpu-preparation-borrow-d3d12-abba.log`。

### 初回準備と命令記録

最初の18入力を処理するwarmupでも、パンの準備は36.06→23.47 msに短縮した。未経験の倍率を処理するズームは165.38→164.75 msで、ほぼ改善していない。倍率変更で必要になるstrokeの構築は次の大きな改善対象である。

命令記録はパン6.92→8.02 ms、ズーム6.74→10.02 msだった。記録時間の増加要因は今回の計測では分離していない。準備と記録を合計するとパン64.54→41.79 ms、ズーム168.36→162.69 msとなり、それぞれ約35%・約3%の短縮である。提出待ちやMap側の記録はこの合計にも含まない。

静止時の準備は0.001 ms未満、命令記録は平均1.11→1.14 msで、table・binding・heap pageの追加はいずれも0。パン6frameで作られるtableは38→36個、ズームは48→36個となった。table生成を完全には解消しておらず、共通描画の内容更新などに改善余地が残る。
