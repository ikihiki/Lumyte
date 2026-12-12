# Map文字描画の3段階最適化とCPU・GPU再計測

複数ラベルの順序付きbatch、距離場矩形の専用GPU形式、保守的な実矩形quadの順に実装した。各段階を独立commitと固定binaryへ保存し、専用dotnet-traceと、traceなしの反復比較を取得した。Text所有のMTSDF、Unicode32 scalar単位のatlas、通常2D命令、64bit packet ID、Builderで選択した図形fallbackは維持している。

**文字GPU passは短くなったが、Map全体の高速化は確認できなかった。** 通常計測の再パン中央値は変更前18.140ms、第3段階19.913ms（約9.8%増）。専用traceでは文字GPU中央値が4.163→3.095ms、Draw数が333.73→152.03/frameへ減る一方、2D側のCPU部分和は9.584→10.649msへ増えた。初回パンとズームの中央値も変更前を上回った。

**静止時は全variantの1200frameすべて16.667ms以内だったが、パン中の60fpsは未達。** 第2段階の距離場専用表現には文字passを短くする効果が見える。第3段階の追加効果は文字GPU 3.104→3.095msにとどまり、クロック変動がある今回の試験で有意な改善とは判断しない。計測後、既定を従来のPage描画へ戻した。3段階の実験経路は `LUMYTE_PACKET_DRAW_MODE=Batch` で明示選択できる。import索引・重複宣言削減の修正は維持している。

以下の段階別数値は、各変更を有効にして凍結したbinaryの結果である。既定をPageへ戻した最終sourceの性能値ではない。最終sourceでは描画一致と既定でcohortを作らないことを検証し、未計測の全体性能改善を主張しない。

次は距離場専用shaderを既存Page経路へ接続し、shader自体の効果とcross-page cohortのCPU費用を分けて測る。その後の候補は、cohortごとに増えたbuffer・placement upload・graph resource宣言を共通arenaへまとめること。trace上ではgraph構築が0.558→1.602ms、推定managed確保が2.768→3.600MiB/frameに増えている。これらとcohort単位の資源管理との因果・改善幅は別段階で確認する必要がある。

## traceなしの反復比較

RTX 4080 SUPER / Direct3D12 / GpuScanline / MTSDF / Dense / Meiryo / 1536×1020 offscreen。変更前A→第1段階B→第2段階C→第3段階D→D→C→B→Aの順で別processを実行した。表は各variantの2runを合算した中央値 / p95（ms）。presentationとvsyncは含まない。

| frame時間 | 変更前 | 第1段階 | 第2段階 | 第3段階 |
| --- | ---: | ---: | ---: | ---: |
| 静止 | 2.178 / 4.694 | 2.014 / 4.548 | 2.150 / 4.682 | 2.052 / 4.391 |
| 初回パン | 25.950 / 47.041 | 37.091 / 58.504 | 34.893 / 63.939 | 35.705 / 63.109 |
| 再パン | 18.140 / 29.564 | 20.806 / 36.398 | 19.223 / 29.661 | 19.913 / 32.221 |
| ズーム | 17.273 / 46.327 | 18.184 / 47.853 | 18.242 / 48.412 | 18.027 / 51.995 |

| whole GPU時間 | 変更前 | 第1段階 | 第2段階 | 第3段階 |
| --- | ---: | ---: | ---: | ---: |
| 静止 | 0.173 / 0.174 | 0.162 / 0.174 | 0.161 / 0.174 | 0.162 / 0.173 |
| 初回パン | 7.773 / 34.111 | 12.833 / 42.045 | 12.597 / 42.508 | 11.415 / 47.360 |
| 再パン | 7.274 / 17.543 | 7.462 / 20.102 | 7.505 / 19.027 | 7.419 / 18.143 |
| ズーム | 6.302 / 7.129 | 6.232 / 7.244 | 6.319 / 7.684 | 6.782 / 8.108 |

| 16.667msを超えたframe数 | 変更前 | 第1段階 | 第2段階 | 第3段階 |
| --- | ---: | ---: | ---: | ---: |
| 静止 | 0 / 1200 | 0 / 1200 | 0 / 1200 | 0 / 1200 |
| 初回パン | 107 / 120 | 117 / 120 | 115 / 120 | 117 / 120 |
| 再パン | 69 / 120 | 89 / 120 | 84 / 120 | 89 / 120 |
| ズーム | 129 / 240 | 143 / 240 | 152 / 240 | 150 / 240 |

GPU時間はgraphics-sessionのwhole-command-buffer timestampで、frameの完了待ち時間に含まれる。frame時間へ加算しない。p50はmedian、p95は昇順配列の `floor((n-1)*0.95)`。2runずつで、GPUクロック・OSスケジューリング・非同期Map/Text公開を完全固定した試験ではない。

### 各runの中央値

| run | 静止 | 初回パン | 再パン | ズーム |
| --- | ---: | ---: | ---: | ---: |
| balanced-a1 | 2.095 | 22.473 | 19.386 | 17.905 |
| balanced-b1 | 2.173 | 28.950 | 20.852 | 18.184 |
| balanced-c1 | 2.082 | 39.215 | 18.831 | 18.335 |
| balanced-d1 | 2.100 | 41.463 | 19.183 | 18.034 |
| balanced-d2 | 1.990 | 30.790 | 20.447 | 17.983 |
| balanced-c2 | 2.226 | 29.167 | 20.235 | 17.754 |
| balanced-b2 | 1.855 | 42.491 | 20.172 | 18.089 |
| balanced-a2 | 2.232 | 30.579 | 17.810 | 17.104 |

### 通常runのGPUクロック

| run | 初回パン graphics MHz p50 | 再パン graphics MHz p50 |
| --- | ---: | ---: |
| balanced-a1 | 2550.0 | 1155.0 |
| balanced-b1 | 2550.0 | 750.0 |
| balanced-c1 | 832.5 | 915.0 |
| balanced-d1 | 900.0 | 1305.0 |
| balanced-d2 | 2550.0 | 825.0 |
| balanced-c2 | 2550.0 | 810.0 |
| balanced-b2 | 975.0 | 1050.0 |
| balanced-a2 | 855.0 | 990.0 |

実行順を反転してもクロックは一定ではなく、初回パンはrun間の時間差が大きい。clock固定や電力設定変更は行っていない。この結果は現在の実行条件における観測値であり、GPU命令数だけによる差や統計的な有意差を示すものではない。

## 専用traceのCPU内訳とGPU文字pass

以下はGPU pass別timestampとdotnet-traceを有効にした別run。上の通常runと混ぜて改善率を計算しない。CPU列は再パン60frameのexclusive elapsed区間の平均（ms/frame）で、関数のinclusive sample換算値ではない。

| 再パン | 2D宣言・部品準備 | graph構築 | 資源準備＋命令記録 | 左3区間合計 | 文字GPU p50 | whole GPU p50 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 変更前 | 5.274 | 0.558 | 3.752 | 9.584 | 4.163 | 8.888 |
| 第1段階：順序付きbatch | 5.326 | 1.628 | 3.786 | 10.741 | 4.082 | 10.507 |
| 第2段階：距離場矩形 | 4.881 | 1.649 | 3.804 | 10.333 | 3.104 | 10.092 |
| 第3段階：保守的quad | 4.914 | 1.602 | 4.133 | 10.649 | 3.095 | 9.482 |

CPUの左3区間はGPU完了待ちを除く2D側の部分和であり、Map/Text worker・Map所有側の更新・submit処理まで含むCPU全体ではない。graph構築はstage 1〜4、資源準備＋記録はstage 5とその内側のstage 6のexclusive区間を合計した。

| 再パンの補助指標 | 変更前 | 第1段階 | 第2段階 | 第3段階 |
| --- | ---: | ---: | ---: | ---: |
| Draw/frame 平均 | 333.73 | 162.78 | 152.12 | 152.03 |
| record/frame 平均 | 2011.85 | 2012.10 | 2012.43 | 2011.77 |
| 描画側の推定managed確保 MiB/frame | 2.768 | 3.695 | 3.559 | 3.600 |
| buffer copy GPU平均 ms | 0.0036 | 0.0242 | 0.0346 | 0.0222 |
| graphics clock中央値 MHz | 1005 | 795 | 825 | 1050 |
| memory clock中央値 MHz | 810 | 810 | 810 | 810 |

クロックは設定を変更せず、nvidia-smiで200ms周期に読み取った。表は各phaseの壁時計区間に実際に存在するsampleの中央値であり、1frame中の周波数を保証するものではない。pass別GPU時間はwhole-command-bufferを分割したもの。平均は合算できるが、中央値同士は合算しない。追加のText生成などのGPU submissionは別記録として数え、graphics-sessionの値へ重複加算していない。

## 検証と再現情報

- CPU：Map118件、Graphics関連22件、compact ABI・変換14件。最終Scene GPU fixtureは実quad診断を含む21件すべて成功（`final-default-scene-gpu.trx`）。
- GPU比較はScalar、Page、Stage1 batch、compact AABB、actual quad、budget0に環境変数未設定の既定を加えた7経路でbyte単位の完全一致を要求。既定はPageとDraw数が一致し、Batch/Compact cohortを生成しないことも確認。回転、shear、反射、拡縮、半透明、複数atlas、内容差し替え、失敗からのretry、snapshot寿命も検証した。新packet GPU fixtureはDX12、ABIとshader compileはWGSL/SPIR-V/DXIL。
- 実quad診断ではproduction vertexを使い、採用、反射、試験形状の面積縮小、不安定変換のfallbackを確認。単にすべてAABBへfallbackして一致した結果ではない。
- 全runで同一Sample DLLと4096名のcatalogを使用。通常8runのPATH hashも一致。CPU/GPU計測中にbuild・GPU test・trace解析は実行していない。
- 通常8runの最終PNGは `382e49991f791fe896bc597ce650c095f97b66d76b1879dea53be36f797f7d2e` で一致。最終328 labels、Ready/Desired12/12、Map/Text/Glyph pending0。主要4phaseのLabels配列も全run一致。背景準備の進行・公開タイミングまで固定したreplayではない。
- 最初の反復比較 `a1`〜`d1` は開発環境スクリプトの繰返し適用で警告が出たため採用していない。設定を一度だけ行う形に修正し、新規processから `balanced-*` の8runを採取し直した。段階別専用traceは各回独立processであり、この問題はない。
- 初回Stage1 traceのEvent11 records/bytesはEventSource overloadの型幅不一致があったため、その2項目は比較から除外。修正後の型付きpayloadをStage1固定版以降で確認した。

| 専用trace | source commit | frame数 | lost events |
| --- | --- | ---: | ---: |
| baseline-trace | 1198509d source; frozen 296ce9e1 libraries and identical Sample harness | 1383 | 0 |
| stage1-fixed-trace | 485a6b10 | 1356 | 0 |
| stage2-trace | 209141fd | 1360 | 0 |
| stage3-trace | 1936bb48 | 1351 | 0 |

全frameのgraphics-session GPU記録を一対一で照合し、自frameの壁時計区間内にあることを検証した。専用traceの未完了frame/stage markerは0。Labels系列と非同期公開の相違、各runのlibrary SHA256、source revision、phase別分布は[集計JSON](data/map-symbol-batching/stage-comparison.json)に保存している。

各source commitと対応するbuild済みDLLを固定し、SHA256を保存した。commit前にbuildしたDLLのProductVersionには直前commitが含まれる場合があるため、ProductVersionだけで段階を判定せず、sourceRevisionとDLL hashを使う。変更前は296ce9e1のlibraryを1198509dの文書更新時点で凍結したもの。Sample DLLは全段階で同じSHA256である。

生の `.nettrace`、`.etlx`、Speedscope、GPU JSONL、clock CSV、TRX、収集・解析スクリプトはローカル `C:/src/Lumyte/artifacts/map-symbol-batching-20261212` に保持。固定binaryは `baseline-bin`、`stage1-fixed-bin`、`stage2-bin`、`stage3-bin`。最初の遅いStage1も `stage1-bin` / `stage1-trace` として残した。

収集は `dotnet-trace` の `dotnet-sampled-thread-time,gc-verbose` とMap/RenderGraph/Graphics Allocation/ParleyのEventSourceを使用。静止600、初回pan60、再pan60、zoom120frameを診断APIで注入した。被覆cache64MiB、画面タイルresolveは0。sample対象datasetは `https://tiles.openfreemap.org/planet/20261122_124456_pt/`。

## 実装・品質・MapLibreとの差

### 段階と固定点

| 段階 | 実装 | 固定点 |
| --- | --- | --- |
| Stage1 | 複数label/pageを描画順にまとめる共有binding・placement経路 | `35da25c` |
| Stage1修正 | 同じnative resourceを繰り返し探索していたCPU宣言処理の修正 | `485a6b10` |
| Stage2 | 2D内部の距離場矩形record、共有buffer、頂点側で不変な値を計算 | `209141fd` |
| Stage3 | 真の矩形から復元した保守的quadでAABB外周の空描画を削減 | `1936bb48` |

比較の起点にもpage内instancingは存在している。Stage1は「1文字ごとのDrawを初めてinstancingにした」変更ではなく、複数label/pageの境界を越えて、互換性のある連続部分を少ないDrawへまとめる変更である。

Text側の公開入力、Unicode範囲単位のMTSDF管理、64bitのキャッシュ識別子は変更していない。Textは引き続き通常の2D描画命令列を渡す。新しい形式は2D内部のコンパイル結果であり、公開glyph入力を追加していない。対応しない命令は従来の経路へ戻る。

### Stage1：描画順を保つ共有batch

同じ2D経路で扱える連続pageをcohortとして保持する。新しいroot引数はplacement配列を参照し、頂点shaderはinstance IDと累積record数から対象pageを選ぶ。pageごとの変換とviewport clipはplacementに入るため、パンなどの変更で保持済みの描画内容全体を書き直す必要はない。

順序を変更するための並べ替えは行わない。別経路の描画などが途中に入ればその位置でDrawを区切り、半透明の重なり、haloとfill、異なるclip範囲の前後関係を保つ。描画単位はGPUのbinding上限、保持予算、既存cohortとの互換性にも制約されるため、すべてが1 Drawになる設計ではない。

cohortは専用のArgumentTablePlanを持つ。元pageのtableで作ったGPU参照をそのまま流用せず、cohort自身のtableへresourceを登録し直す。退役は既存のadmissionとGPU完了の境界に従い、使用中のpage、atlas参照、bufferを途中で破棄しない。

#### 発見したCPU退行と修正

最初のStage1計測ではDraw数が減った一方で、CPUの宣言処理が遅くなった。traceでは`AppendRun`から呼ぶ`GetOrImportShaderDataBuffer`／`GetOrImportBuffer`が、resource一覧に対して`OfType`と`FirstOrDefault`の線形探索を繰り返していた。共有arenaの複数rangeも、同じphysical bufferであることを確認する前にimport探索へ入っていた。cohortのbufferが増えると、検索対象と検索回数が同時に増える構造だった。

`485a6b10`ではnative allocationの参照identityによるimport索引を設け、rangeの宣言はphysical bufferの重複確認に通った場合だけimportするようにした。修正後traceでこのCPU退行の解消を確認した。最初の遅いStage1を、そのまま後続段階の比較基準にはしていない。

初回のGPU時間増加については文字pass以外のpassも増えており、GPUクロックなどの条件も確認対象にしている。Draw数の減少だけを根拠にGPUが速くなるとは判断しない。

### Stage2：距離場矩形を2D内部でコンパイル

対象は、既存のretained packet経路が受け入れる、単色の距離場paintを持つ矩形である。内部clipを持つpageなど、条件に合わない入力は従来の表現を使う。viewport clipは引き続き適用する。

内部表現は次のように分けた。

- `DistanceFieldRectangleRecord2D`：144B。描画bounds、矩形の逆変換、元矩形、距離場の逆変換、atlas範囲、texture寸法・距離範囲、色を保持する。
- `DistanceFieldBinding2D`：Texture／Sampler参照の32B。実際のView／Samplerの参照identityでcohort内共有する。
- placement：128B。ページのrecord区間、変換、viewport clipを保持する。
- batch root：32B。今回描くplacement区間とinstance総数を指定する。

位置、色、変換はfloat32を保ち、16bitへの量子化は加えていない。record内の使っていなかった成分へ、binding indexや離散的なsampling flagsをbitcastで格納する。

cohort内のrecordとbindingを連続配列にし、全placementでrecord・binding・placementの3本のbuffer参照を共有する。144B recordをpage単位でstorage buffer alignmentへ合わせた場合のpaddingと、pageごとのdescriptor消費を避けるためである。placementのmode 2で未使用だった`Reserved0`をrecordの開始offsetに使う。

各コンパイル結果のtexture番号やsampler番号は、そのコンパイル内だけの番号である。別labelで同じ番号になっても同じresourceとは限らない。そこで、cohortへ入れる前に実View／Samplerへ解決し、そのidentityで共有binding indexを割り当て直す。

#### 頂点側へ移した処理と、fragmentに残した処理

頂点側で色、矩形のpixel footprint、距離復元に使う幅、MTSDF縮小時のtrue-distance混合係数など、不変な値を計算する。fragmentがpaint directory、子paint、汎用image descriptorをたどる必要を減らした。

通常の矩形・clip内部では1回の距離場評価を使い、矩形またはclipの境界では相関を保った4×4 sampleを使う。atlas端のdecalなどは従来のtap処理を残しているため、「どの画素でもtextureを必ず1回しか読まない」という意味ではない。

MTSDFのRGB median、縮小時のalpha true-distanceへの混合、haloの距離と半径、色の乗算、clipと形状の相関を維持する。haloとfillの描画recordを無条件に1つへ統合する変更ではない。

**最終的なUV／形状／clip座標を頂点から補間して使う案は、今回の採用経路から外した。** 実GPU比較で画素差が出たため、`LUMYTE_DISTANCE_FIELD_EXACT_COORDINATES=1`を既定にし、中心および各subsampleの座標をfragmentで従来と同じ式・演算順で評価する。不変な距離復元係数と色の前計算は維持している。単に比較の許容誤差を広げて通す対応はしていない。

#### clip境界で見つかった1sample／16sample選択の不一致

元の内部経路は`outer == 65535`、すなわち16個のclip sampleがすべて内側であることを条件に1sampleを選んでいた。最初のcompact実装は、pixel全体がclip内にあるという保守的分類だけで1sampleを選んでいた。

clipがpixelの角だけを横切る場合、pixel全体は内側と分類できなくても、4×4 sample全点は内側になり得る。この場合に新旧で異なる距離復元フィルタを選んでしまい、回転clipの境界沿いに実際の色・alpha差が生じた。

修正では、従来と同じ独立したviewport maskを先に作り、内部経路の条件を`outer == 65535`に戻した。paint loopはそのmaskをconsumeする。これにより、座標の正確な評価だけでは残っていた差も解消した。pixel角がclip外でも全subsampleがclip内になる条件を、専用GPU回帰テストにも追加した。

#### backend条件

shader artifactはWGSL／SPIR-V／DXILをコンパイルするが、compact cohortの実行対象は現在DXIL／SPIR-Vであり、WGSL経路では従来のpage経路へ戻る。shaderの頂点出力は13 locations／44 scalar componentsである。今回、この最適化だけのために公開DeviceCaps項目を追加していない。

### cold時と保持メモリのコスト

この変更はfallback用の元page資産を削除するところまでは行っていない。元pageのGPU bufferと初回uploadを保持し、compact cohortはそれとは別に保持する。未uploadの元pageを残すとCPU側のupload用配列をさらに延命することにもなるため、今回の段階では元の初期化・解放契約を優先した。

compact用のCPU sourceは、旧image descriptor配列を保持する代わりに144B recordと解決済みresource参照を保持する。cohortでは共有binding indexへ再配置したrecord配列、binding配列、GPU buffer、upload buffer、placement配列、native tableが追加される。これらをowner予算へ課金する。

したがって「144Bへコンパイルしたから、システム全体のGPUメモリやcold転送量が必ず減る」とは言えない。比較表では、warm時のshader・記録処理の改善と、cold準備・upload・retained bytesを分けて示す必要がある。保持内容が安定しているcohortではimmutableなrecord／bindingやtableを作り直さず、placementを更新する。

### 予算fallbackの範囲

共有batchの追加保持には独立した上限があり、既定は32MiBである。これはsessionのresident予算とは別枠で使ってよいメモリではなく、共通ownerのresident予算にも課金される。Mapのsession予算内に追加資源の余裕が必要になる。

既知の予算拒否やbinding容量の非対応では、optional cohortを使わず元page描画へ戻る。必須pageの準備で予算不足になった場合は、その実行でまだ使用されていないoptional cohort/sourceを解放してから再試行する。作成途中の失敗ではplan、作成済みbuffer、予約済み予算を返却する。

これは任意の資源不足を必ず救済する保証ではない。同じadmissionで既に使用したcohortや、GPU完了を待っている資源は安全な退役まで保持する。任意の宣言callbackや描画準備を巻き戻して実行し直す仕組みは追加していない。host/native allocationの予期しない失敗、device error、cancelまでを通常のbudget fallbackとして隠す設計でもない。

### Stage3：保守的な実矩形quad

Stage2のvertexは引き続き従来のAABBを描いている。Stage3では`Shape0`と`InverseX/Y.xyz`から本来の矩形を復元し、deviceへの変換を反映したquadを候補にする。`DeviceBounds`という既に広がったAABBを単に回転する方式ではない。

ただし、真の矩形をそのままrasterizeすると、pixel centerが形状外でも4×4 sampleが形状に入る画素を落とし得る。そのためdevice→shape変換の各行のL1 normに0.75pixelを掛けた量で形状範囲を広げる。sampleの中心からの最大offsetは各軸0.375pixelなので、これは算術誤差に余裕を持たせた保守的なquadである。

非有限値、空矩形、特異・不安定な変換、極端な座標、誤差推定の条件外、候補が旧AABBに収まらない場合は、そのまま旧AABBへ戻る。採否はcornerに依存せず、同じinstanceの全頂点で一致する。反射を含む変換でも既存の`CullMode.None`を維持する。

fragmentの座標式、clip mask、内部1sample／境界16sample、描画順、recordの形式は変更しない。誤差推定はshader compilerの全浮動小数点挙動の形式証明ではないため、実GPUでの画素一致を受入条件にする。

Stage3では通常のGPUテスト20件に加え、実際のquad採用を調べる診断1件が成功した。test専用fragmentの色分けで採用を確認し、反射した形状、意図的に長い矩形での描画面積がAABBの0.7倍未満になること、不安定な変換がfallbackすることを検証した。すべてfallbackした結果だけを画素一致として受け入れてはいない。この面積判定はテスト用形状の採用確認であり、実地図の速度改善率を表す数字ではない。

### 比較の切替と検証済みの範囲

比較では次の経路を区別する。計測後の既定はPageへ戻している。Stage1〜3を試すときは、下の個別設定に加えて `LUMYTE_PACKET_DRAW_MODE=Batch` を指定する。

| 設定 | 主に確認するもの |
| --- | --- |
| `LUMYTE_PACKET_DRAW_MODE=Scalar` | 既存のscalar描画oracle |
| 既定、または `LUMYTE_PACKET_DRAW_MODE=Page` | 既存のpage単位instancing |
| `LUMYTE_DRAWING2D_DISABLE_COMPACT_DISTANCE_FIELDS=1`、batch有効 | Stage1の共有batch |
| compact有効、`LUMYTE_PACKET_QUAD_MODE=Aabb` | Stage2の距離場矩形、旧AABB |
| compact有効、quad既定 | Stage3のquad候補＋fallback |
| `LUMYTE_PACKET_BATCH_BYTES=0` | optional batchを使わないbudget fallback |

Stage2固定時点では、新規CPUテスト14件とGPUテスト20件が成功した。GPU比較はScalar／Page／Stage1共有batch／compact batch／budget0を区別し、byte単位の一致を要求した。複数atlas、半透明とhaloの重なり、描画順の変更、fractionalなviewport、回転、shear、反射、拡大・縮小、保持済みsnapshotの再利用や退役を含む。

compactが実際に作られたことはcold-onlyの`PacketCompactBatchCreated` eventで確認する。compactを無効にした経路ではこのeventが出ないことも検証する。差が出た場合はRGBA画像、差分の位置、最大差、RMSを保存し、原因を切り分けた。Stage3固定時点では、対象CPUテストのMap118件、Graphics関連22件、compact14件も成功した。

性能の比較では、段階ごとの固定binary、同じ地図データと操作列、準備完了の条件、描画情報を揃える。trace付きの結果は主に原因と関数内訳の確認に使い、最終の時間比較はtraceなしの複数runと区別する。GPU timestamp scopeの有無、GPUクロック、画像一致、Draw数、cold転送、保持bytesも併記し、1回の全体GPU時間だけでshader変更の効果を断定しない。

### MapLibreから取り入れた考え方と相違

調査対象はMapLibre Nativeのcommit `0e98316e4da449236147ed563e61593661fe83f7`に固定した。指定された[render_symbol_layer.cppの1146〜1154行](https://github.com/maplibre/maplibre-native/blob/0e98316e4da449236147ed563e61593661fe83f7/src/mln/renderer/layers/render_symbol_layer.cpp#L1146-L1154)は、instancing時にinstance属性を設定し、共有quadの頂点・indexを渡す部分である。MapLibre自体を今回と同じ条件で実行した性能比較ではない。

このcommitのsymbol instancingはMetal／Vulkanで有効であり、全backendに共通する実装ではない。共有quadは4頂点と6indexで、instance dataから各記号の四隅を選ぶ。[backend条件](https://github.com/maplibre/maplibre-native/blob/0e98316e4da449236147ed563e61593661fe83f7/include/mln/shaders/layer_ubo.hpp#L73-L76)、[共有quad](https://github.com/maplibre/maplibre-native/blob/0e98316e4da449236147ed563e61593661fe83f7/src/mln/renderer/render_static_data.cpp#L59-L65)、[index](https://github.com/maplibre/maplibre-native/blob/0e98316e4da449236147ed563e61593661fe83f7/src/mln/renderer/render_static_data.cpp#L97-L101)

MapLibreは静的なsymbol layoutと、placement用のprojected position／angle、fade opacityを分離している。基本の静的layoutは16bit値を中心とする44B相当で、dynamic位置・角度12B、opacity4Bが別にあり、さらに必要なsort indexやdata-driven paintが加わる。位置やsizeを目的に合わせて量子化し、頂点shaderで実quad、UV、font scale、gamma補正用係数、色などを準備する。[packing](https://github.com/maplibre/maplibre-native/blob/0e98316e4da449236147ed563e61593661fe83f7/src/mln/renderer/buckets/symbol_bucket.hpp#L318-L390)、[instance読み出し](https://github.com/maplibre/maplibre-native/blob/0e98316e4da449236147ed563e61593661fe83f7/include/mln/shaders/mtl/symbol.hpp#L288-L369)、[頂点処理](https://github.com/maplibre/maplibre-native/blob/0e98316e4da449236147ed563e61593661fe83f7/include/mln/shaders/mtl/symbol.hpp#L385-L469)

通常のSDF fragmentはatlasのalphaをsampleしてsmoothstepで復元する。haloとfillは別drawであり、halo内部の除外も行う。LumyteのMTSDFによるRGB median、縮小時のalpha true-distance混合、汎用2Dのclip・形状境界の相関sampleと同じ処理ではない。[SDF fragment](https://github.com/maplibre/maplibre-native/blob/0e98316e4da449236147ed563e61593661fe83f7/include/mln/shaders/mtl/symbol.hpp#L472-L529)、[halo／fill別draw](https://github.com/maplibre/maplibre-native/blob/0e98316e4da449236147ed563e61593661fe83f7/src/mln/renderer/layers/render_symbol_layer.cpp#L1188-L1218)

今回取り入れたのは、保持する描画内容とplacementを分離すること、共通bindingの下で順序付き描画を集約すること、fragmentに渡す前に内部表現を具体的な距離場矩形へまとめること、真のquadで不要なfragmentを減らすこと、という設計である。Lumyteでは公開glyph入力を増やさず、MTSDFとclipの既存品質を保つため、MapLibreのsymbol専用layoutをそのままコピーしてはいない。44Bと144Bは含む情報・機能・別bufferへ分離している項目が異なり、その数字だけでは総転送量や性能を比較できない。
