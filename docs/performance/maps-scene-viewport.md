# Scene所有ViewportへのMap接続

PRで参照できる測定資料：

- [実ウィンドウの条件別集計](data/maps-scene-viewport-20261210/desktop-comparison.json)
- [走査線準備の再利用別集計](data/maps-scene-viewport-20261210/scanline-preparation.json)
- [パン・zoom前後の固定UI画素比較](data/maps-scene-viewport-20261210/ui-bands.json)
- [はみ出し修正後の実マップ](data/maps-scene-viewport-20261210/viewport-clip-fixed.png)

## 2026-12-10 実マップのはみ出し修正

`StrokeMethodRenderer2D.RecordAsync`は`presentationClip`を受け取っていたが、最終出力passの`SetState`が設定する画面全体のscissorを上書きしていなかった。準備済みstrokeを移動・拡大すると、Viewport外のUIへ描画された。最終出力passに指定clipのscissorを設定し、幅または高さが0のclipでは描画を省略するよう修正した。形状生成用のmask/compute領域はそのままとした。

実GPU回帰テスト`ScanlineStrokeRespectsViewportClipAsync`を追加した。塗りつぶしと太い線を含むViewportに1.5倍の親transform、pan、camera zoom、復帰を適用し、外側の全画素が固定UI背景のままであることと内容の可視性を確認する。修正前は外側画素(60,21)で失敗、修正後は成功した。既存の標準Rendererとの画素比較・復帰テストも合わせて2件成功。Release sample buildと`git diff --check`も成功した。

実ウィンドウのDirectX12 GPU走査線で新規tile取得、zoom 12/13/14、登録範囲外への移動と復帰を診断APIから実行した。7枚の1536×1152 screenshotすべてで、地図外の上部90行と下部42行のSHA-256が初期表示と一致した。最終復帰はtile 12/12、描画エラーなし。成果物は`C:/src/Lumyte/artifacts/maps-viewport-clip-fix/`の`navigation/`、`ui-bands.json`、`final.png`へ保存した。表示確認用のウィンドウはImmediate提示で開いたままとした。

## 2026-12-10 命令記録区間の追加分解

従来のgraph stage 5「record」はGPUコマンド発行だけでなく、資源確保、非同期CPU準備、shader reference解決を含む。GPU完了待ちは含まない。`LUMYTE_GRAPH_RECORD_DIAGNOSTICS=<jsonl>`で準備stepと各描画passを分けて実測した。反射cache修正後・Immediate・Dense・120回の往復ドラッグで、次の内訳になった。

| 区間 | ドラッグms/frame | 復帰後静止ms/frame |
| --- | ---: | ---: |
| CPU準備step | 28.89 | 0.11 |
| 描画passのコマンド発行 | 4.66 | 2.85 |
| 宣言資源の確保 | 0.02 | 0.02 |
| 既存stage 5の区間全体 | 32.91 | 3.37 |

大部分は`DrawingScanlineSceneState.Admission.PrepareAsync`だった。追加の`LUMYTE_SCANLINE_PREP_DIAGNOSTICS=<jsonl>`で要素ごとの再利用を調べた別実行では、パン中の非Viewport要素約4.84個/frame、約1,842命令分の再準備が27.48msだった。5個のlabel overlayのうちほぼ全部が更新される。63個のViewport tile/style要素、18,567命令分は再利用され、準備合計0.01ms。復帰後静止は5個のoverlay、1,928命令分も再利用された。最初と最後のframe完了timestampの間で準備記録を選ぶ近似集計であり、両実行のlabel数は326と309で異なる。

原因の連鎖は以下である。

1. `MapSession.UpdateDrawingScene`はcamera変更時にlabelをscreen-spaceで配置し直し、style passごとのoverlayを`ReplaceContent`する。
2. labelはglyphの`FillPath`やhaloの`StrokePath`に展開され、GPU走査線の対象になる。標準部品の更新だけが原因という前段階の推定は、この追加計測で修正された。
3. overlayのcontent revisionが変わるため、`DrawingScanlineSceneState.PrepareAsync`の既存資産再利用条件を満たさない。`Remove(entry.Node)`で準備済みrendererを破棄し、新しい`FillMethodRenderer2D`へ`PrepareSceneAsync`する。
4. CPUの形状変換、走査線用geometry/row情報、stroke準備、upload用データとbufferの準備が再実行される。`FillMethodRenderer2D`はshared scratchを使っても、geometry/row cacheはrenderer instanceごとに持つため、overlay置換に伴うrenderer破棄を越えて再利用できない。

したがって改善対象はMapのlabel overlayの更新粒度と2D側の準備資産のidentityである。glyph/labelをlocal座標の安定した内容として保持し、移動はtransform、採用・非採用は可視性で更新する方向が有効。衝突判定や表示文字列が変わった要素だけを置換し、画面座標が変わっただけで全glyphの走査線準備を捨てない構成が必要である。今回は分解計測までで、このlabel保持方式の変更は未実施。

成果物は`C:/src/Lumyte/artifacts/maps-record-detail/`と同`nodes/`。後者の`summary.json`に再利用別の命令数・準備時間を保存した。診断追加後のRelease buildと`git diff --check`は成功した。

## 2026-12-10 実画面の遅延原因調査

実行GPUはnative adapterログで`adapter 0: NVIDIA GeForce RTX 4080 SUPER`と確認した。UIあり・Mapのみ・UIのみ、FIFO・Immediate、反射情報cache修正の前後を順に実行した。条件は1536×1152、Dense、zoom 14、各静止5秒、120回の診断API Move。各実行はタイルを新規取得するためlabel数は完全には一致せず、以下は傾向比較である。

| 条件 | 復帰後の平均frame ms | 完了Hz | GPU命令記録ms |
| --- | ---: | ---: | ---: |
| 修正前・FIFO・UIとMap | 262.02 | 3.82 | 87.56 |
| 修正前・FIFO・Mapのみ | 261.37 | 3.82 | 4.16 |
| 修正前・FIFO・UIのみ | 259.55 | 3.85 | 79.41 |
| 修正前・Immediate・UIとMap | 123.45 | 8.15 | 86.22 |
| cache修正後・FIFO・UIとMap | 260.91 | 3.83 | 5.08 |
| cache修正後・Immediate・UIとMap | 18.44 | 54.04 | 3.36 |
| cache修正後・Immediate・UIのみ | 12.47 | 60.01 | 1.55 |

### CPUの確定原因

`GraphicsPipelineRenderEncoder.ValidateExecution`とcompute側がdraw/dispatchのたびに`Artifact.GetTarget`を呼んでいた。このAPIはcodeとreflection文字列を抽出し直す。`ShaderDataLayout.HasRoot`のcache keyは返された`ShaderTargetData`の参照なので、毎回新しい対象になり、JSON解析とcloneを繰り返していた。

15秒の静止中sampled-thread-time traceでは、この検証経路のinclusive stackが約6.4秒、reflection取得が約4.7秒、GetTargetが約1.5秒を占めた。これらは待機も含めたスレッド時間の推定でありCPU使用率そのものではない。弱参照のartifact所有cacheへroot有無だけを保存する内部`GraphicsShaderRootCache`を追加し、両encoderから利用するよう修正した。検証は省略していない。修正後のFIFOでも命令記録は約5msへ下がったため、このCPU要因は前後比較でも確認できた。

### 提示同期の確定範囲

地図を除いてもFIFOでは約260msだった。修正前のUI単独では、Immediateにすると提示用submission待ちが約157msから0.9msへ下がった。cache修正後のMapもFIFO約261ms、Immediate約18msである。この環境のFIFO提示経路が約4fpsの主因である。ただしDXGI、driver、DWM、仮想monitorのどの層で長く待つかは未確定で、DirectX12全般の性能とは断定しない。前面化しても低速状態は再現した。OS取得値はNVIDIA側60Hz、Meta Virtual Monitor側120Hzだった。

`LUMYTE_UI_PRESENT_MODE=Immediate`は比較用のopt-inであり既定はFIFOのままとした。Immediateで得た54HzはFIFOで60fpsを維持できた証拠ではない。`ui-present`と`graphics-session`のラベル、完了timestampをGPU JSONLへ追加し、前回のような無識別command bufferの推定を避けた。

### cache修正後に残る負荷

Immediateの同一Map実行の復帰後静止では、Map同期0.04ms、宣言0.36ms、命令記録3.36ms、GPU session command buffer 12.34ms、全frame18.44msだった。ドラッグではMap同期14.94ms、宣言0.53ms、命令記録31.25ms、GPU13.41ms、全frame62.33ms（完了15.49Hz）。GPUとpreviewの値は同区間の最初と最後のframe完了timestampの間で選んだ近似集計で、同一frameの厳密な合計ではない。

Mapの`UpdateDrawingScene`はcamera変更のDisplayRevision更新に応じて`RecordLabels`とoverlay `ReplaceContent`を実行する。タイル内容は再利用されるが、screen-space label overlayの配置と標準部品の更新・記録が移動時に残る。ここは次のCPU最適化対象である。実画面のはみ出しについては、strokeの`RecordAsync`が受け取った`presentationClip`を描画scissorへ反映していないことも確認した。clipの修正と画素検証は今回のcache変更には含めていない。

成果物は`C:/src/Lumyte/artifacts/maps-desktop-cause/`。`comparison.json`、各条件のinput/preview/GPU JSONL、`cpu-sampling/static.nettrace`とSpeedscope、`static.speedscope.json.summary.json`を保存した。Release build成功、既存GraphFinalRoot/PublicGraphEncoderConsumer/PublicGraphEncoderSelectionの54件成功、`git diff --check`成功。

## 2026-12-10 実ウィンドウ測定

BuilderのGPU走査線をDirectX12 HWND surfaceへ接続して測定した。RTX 4080 SUPER、driver 617.14、1536×1152 pixel、Dense、zoom 14、取得12/12 tile、311 labels。`LUMYTE_UI_GRAPHICS_BACKEND=Direct3D12`、`--scene-viewport --profile-input <json> --verify --screenshot <png> --keep-open`を使用した。入力は診断APIで180回のMoveを60Hz目標で配送し、前後に10秒ずつ静止した。移動・復帰の検証は成功した。

| 区間 | 完了frame数 | 平均frame処理ms | p95 ms | frame完了Hz |
| --- | ---: | ---: | ---: | ---: |
| 静止・操作前 | 37 | 271.97 | 278.83 | 3.85 |
| ドラッグ往復 | 12 | 265.62 | 321.93 | 3.76 |
| 静止・復帰後 | 37 | 260.54 | 265.69 | 3.83 |

frame処理時間はUIプロファイルstage 8の描画・提示・完了待ち。完了Hzは同区間の最初と最後の完了時刻の差から求めたもので、表示器の走査完了を測ってはいない。すべてのframeが16.67msを超え、実ウィンドウ経路は60fpsを満たさない。非表示targetだけの既存測定とは解像度・UI合成・提示処理が異なるため、直接の性能回帰比較には使わない。

stage 9（Scene描画を含む準備）は平均186.10/244.24/166.94ms、提示用submission待ちは82.99/19.81/88.91ms、Present呼び出しは0.22/0.20/0.19ms（操作前/ドラッグ/復帰後）。stage 9にはGPU完了待ちも含まれるためCPU専用時間ではない。現在のGPU JSONLは全command bufferのtimestampのみで、入力区間・描画用途の識別子を持たない。区間別GPU時間の確定には追加の対応付けが必要。

保持tile/style登録は72、CPU chargeは50,541,408 bytes。累計ContentBuildsはframe 120〜480で800のままで、静止中のtile内容再生成は認められない。800には起動時のwheel検証などが含まれる。実画面では地図が上下のUI領域へはみ出す問題も見え、合成経路のclipについて別途確認が必要。

成果物はcheckout外の`C:/src/Lumyte/artifacts/maps-desktop-builder-profile/extended/`へ保存した。`input.json`は入力と全stage実測、`summary.json`は集計、`desktop.png`は表示画像、`stdout.log`はtile取得・camera復帰・保持内容の確認、`gpu-snapshot.jsonl`は共有読み取りで保存したGPU timestampを含む。Release buildは警告・エラー0で成功した。

2026-12-10、RTX 4080 SUPER、Direct3D12、1536×1020、OpenFreeMap Tokyo、Dense、日本語フォント、GPU走査線で測定した。元データは`artifacts/maps-scene-profile-v2/results.json`、描画結果は同ディレクトリの`final.png`である。オンライン取得の完了時刻により採用タイルやラベル数は変動する。

Mapは`MapDrawingScene2D`に通常の2D命令を渡し、`DrawingRenderer2D`と`GraphicsPipelineSession`で実行する。Builderの`Use`へ渡す部品だけを変更でき、Map、Scene、Viewport、実行の入力型を交換する必要はない。

## 実測値

各静止区間とパンは60フレーム。CPUはMap.AdvanceとSceneへの同期、renderは共通Sessionの準備・記録・送信・実GPU完了待機の合計である。GPU timestamp、画面提示、実画面のFPSは含まない。

| 区間 | CPU平均 ms | render平均 ms | render P95 ms | タイル内容の累積build |
| --- | ---: | ---: | ---: | --- |
| 静止 | 0.19 | 26.22 | 33.22 | 72→72 |
| 連続パン | 26.65 | 63.64 | 108.18 | 72→72 |
| 960px移動先 | 16.51 | 56.24 | 77.06 | 72→96 |
| 元の視点へ復帰 | 0.54 | 21.43 | 27.40 | 96→96 |
| ズーム先の取得完了後 | 0.26 | 12.49 | 32.97 | 512→512 |

初回実行は1908ms。初回のGPU資源作成や準備を含む。ズーム移行中の12フレームには取得待ちと命令の再構築を含み、Readyが0のフレームを定常性能として扱わない。取得完了後は12タイルがreadyになり、ラベルも表示した。ズーム待機中は保持済みのタイルとラベルを再投影する。

パンではタイル内容を再構築せず、復帰でも内容を再利用した。最後の元視点ではCPUタイル命令の保持見積もりが約48.2MiBである。CPU回帰テストでも標準方式・GPU走査線の両方について、パンと画面外からの復帰の転送0バイト・copy 0回を確認した。

60fpsの16.67msには、拡大側の静止と連続パンが収まっていない。CPU側はラベルの配置とScene同期、render側はタイル・style passごとの準備・記録とGPU実行を分けて再計測する必要がある。本測定のrender時間をGPU実行単体のボトルネックと解釈しない。

## 検証と残る問題

- MapのCPUテスト99件、Drawing2DのCPUテスト551件、共通RenderGraphのCPUテスト271件が成功した。
- Direct3D12の実GPUで、同じSceneに対する標準方式とGPU走査線の画素比較、穴、前後関係、パン、画面外への移動と復帰、要素削除を確認した。
- WgpuのGPU走査線単独の連続再利用は成功したが、同一device上で別の標準Rendererのパス描画と交互に実行するとnative device lossが再現する。
- Wgpuを使うdesktopサンプルでもdevice lossが再現した。実ウィンドウでの移行は未完了である。
- 標準方式の実地図計測は別のGPU実行と重なり、device removedで失敗したため比較値に採用していない。

APIの交換とDirect3D12の接続は確認できたが、desktopまでの完了や、全方式での60fps達成を示す結果ではない。

## Builderによる部品構成への移行

Rendererの方式enumを削除し、`DrawingPipelineBuilder2D.Use`、`Select`、`SelectCommand`で描画部品を選ぶ構成へ移した。Mapも同じBuilderを使う。保持Sceneでは一要素内の連続した命令runごとに部品と準備資産を保持し、部品が複数回登場しても描画順序と資産の独立性を保つ。

GPU走査線の準備倍率には実際の最大特異値を使う。以前使っていた幾何flattening用の保守的な倍率は、等倍でも√2となり、別部品の描画と重ねると被覆境界の画素がずれた。整数位置の半透明パスと標準矩形を交互に描く実GPUテストで修正を確認した。

再計測データは`artifacts/maps-builder-components-profile/results.json`と`final.png`である。1536×1020、Direct3D12、Denseでラベル347件を含む。前回とは表示内容や取得タイミングが異なる。

| 区間 | Map CPU平均 ms | Session完了までの平均 ms |
| --- | ---: | ---: |
| 静止 | 0.20 | 18.96 |
| 連続パン | 24.78 | 68.59 |
| 元の視点へ復帰 | 0.51 | 18.53 |
| ズーム先の取得完了後 | 0.25 | 10.47 |

パンのタイル内容buildは72→72、復帰は96→96であり、ズーム先と元の視点のどちらも12/12タイルの取得を確認した。Session時間は準備、記録、送信、GPU完了待機の合計であり、画面提示のFPSではない。

移行の検証範囲は以下のとおりである。

- Map・部品構成のCPUテスト103件、既存Builder・Session関連のCPUテスト44件が成功した。
- 保持Sceneの全体選択と命令選択、A/走査線/B/走査線/Cの順序、Builder変更後の構成固定、選択変更時の資産退役、パン・復帰時の転送0バイトを確認した。
- Direct3D12では同じSceneの標準描画との画素比較、Wgpuでは一つのRenderer内の部品混在と連続再利用を確認した。
- Wgpuで別の標準Rendererと交互に実行した場合の既存device lossは、倍率修正後も再現した。
- Graphics全体の試行ではツールPATH不足と旧Rendererのバッファ数期待値差分を含む失敗があり、全体成功とは扱っていない。Builder関連44件はツール環境を整えて別途実行した。
