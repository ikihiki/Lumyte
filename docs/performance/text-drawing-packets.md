# Unicode範囲MTSDFと汎用描画パックの計測

2026-12-11、`codex/text-mtsdf-packets`の実装で測定した。静止時は16.67ms以内だが、パンはpath基準より遅く、今回の実装で移動時の高速化は達成していない。基盤と計測を分けてレビューするためdraft PRとする。

## 実装と比較対象

- `Vector`: MTSDF contextをSceneへ接続せず、通常のpathをGPU走査線Builderで描画する。
- `Mtsdf`: Text所有のUnicode連続32 scalar単位テクスチャと64bit描画パックを使う。未準備・必須合字・大文字等はpathを同じBuilderの図形部品へ送る。
- 両方式とも同じ実装内のMap label保持、衝突判定、静止raster cacheを使う。main全体との比較ではなく、同一ブランチで文字方式だけを切り替えた比較である。
- TTCの先頭face選択を固定した。修正前は別engineでの範囲取得が異なるfaceを選び、一致チェックで不要なpath fallbackを起こしていた。

## 条件

Windows、RTX 4080 SUPER、Direct3D12、Release、1536×1020のoffscreen描画、PixelScale=1.5、Dense detail。GPU検証は別実行とし、比較中にビルドやテストは動かしていない。

OpenFreeMap datasetは`https://tiles.openfreemap.org/planet/20261122_124456_pt/`。fontはMeiryo TTC、先頭faceはMeiryo、SHA-256は`13481D4A393D30A166E877696337262E2CC16C50E5083B316B8CE4824537226C`。

各比較内で4096件の名前catalogを固定し、Vector→Mtsdfの順で同じpan/away/return/zoomを実行した。static、pan、pan-repeatは各60 frame。両方式のlabel数とtile ready数の系列一致を確認した。全体描画と文字のみは独立した採取なので、両者を引き算して地物の時間にはしない。

wallは文字転送、Map/Scene同期、RendererとGPU完了待ちを含む。GPUは`graphics-session` timestampであり、Text contextが別submissionで行うatlas転送は含まない。その転送待ちはwallへ含む。画面へのpresentや入力応答を含むdesktopのfps計測ではない。GPU timestampとframe数の一致も確認した。

## 地図全体

時間はms、p50/p95は60 frameの中央値/95 percentile。

| 方式 | 区間 | wall p50 | wall p95 | Map CPU p50 | Renderと待機 p50 | GPU p50 |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| Vector | 静止 | 3.99 | 4.51 | 0.41 | 3.49 | 0.01 |
| Mtsdf | 静止 | 3.28 | 4.92 | 0.83 | 2.32 | 0.08 |
| Vector | pan | 59.72 | 112.58 | 17.22 | 42.14 | 21.10 |
| Mtsdf | pan | 208.11 | 278.18 | 17.79 | 183.49 | 52.64 |
| Vector | pan-repeat | 49.03 | 58.27 | 14.76 | 33.28 | 20.06 |
| Mtsdf | pan-repeat | 251.72 | 299.84 | 17.48 | 231.94 | 57.17 |

静止のlabelは306件、pan中は306〜326件。Mtsdfの静止60 frameでは生成・転送・run再構築・label content再登録はいずれも0、全frameが16.67ms以内だった。静止GPUは両方式とも主にraster cacheの合成なので、MTSDF自体の描画速度の証明にはならない。

Mtsdfのpanは67範囲を新規生成し、9,887,744 bytesを転送した。pan-repeatでも2範囲・262,144 bytesの追加があるため完全な事前準備済み区間ではない。ただし追加がほとんどないpan-repeatも遅く、生成・転送だけでは説明できない。静止時のMTSDF画像は38,428,672 bytes、pan-repeat末尾では56,672,256 bytes。

冷間のwarmupはVectorが13 frame/129ms、Mtsdfが180 frame/30.63秒だった。これは範囲生成、初回pipeline準備、転送、frame実行を合算した経過であり、生成workerだけの所要時間ではない。単一frameの初回値はJITと実行順に強く依存するため、方式の速度判定には使わない。

## 文字だけ

同じ処理で地物nodeを非表示にした独立した比較。静止342 label、pan339〜374 label。

| 方式 | 区間 | wall p50 | wall p95 | GPU p50 |
| --- | --- | ---: | ---: | ---: |
| Vector | 静止 | 11.35 | 12.24 | 0.01 |
| Mtsdf | 静止 | 4.85 | 5.81 | 0.06 |
| Vector | pan | 60.84 | 109.30 | 20.66 |
| Mtsdf | pan | 232.28 | 321.09 | 22.52 |
| Vector | pan-repeat | 44.32 | 51.39 | 13.94 |
| Mtsdf | pan-repeat | 304.97 | 369.50 | 14.98 |

pan-repeatのMtsdfはRendererと待機がp50=272.86ms、GPUが14.98msで、wall増加の大部分はGPU描画時間の増加ではない。GPUとCPUは重複するため中央値を差し引いた値をCPU命令記録時間とは扱わない。現計測には命令記録内部のspanはなく、詳細な場所の特定には追加計測が必要である。

Mtsdfのwarmupは286 frame/39.02秒。静止時44,146,688 bytes、pan-repeat末尾66,699,264 bytesの範囲テクスチャを保持した。

## 制約と次の改善対象

純粋な距離場batchは共通transformで再利用する。一方、可視labelの追加・削除・順序変化でbatch membershipが変わるとstreamを再準備し、pathが混ざるbatchはpixel精度維持のため配置変更でも再準備する。この保持粒度とbinding/命令準備を先に計測する必要がある。

範囲単位で多数のtexture/view/samplerを参照するコスト、batch再構築、命令記録を分離する。現結果からshader演算だけを最適化してもパンのCPU側の増加は解消しない。sampler共有、範囲bindingのまとめ方、可視集合の変化から独立した保持streamは次の候補である。

範囲cacheは既定64MiBまで保持し、LRU退避は未実装。上限後は新規範囲をpathで描く。生成・転送pixelのCPU容量とGPU容量を計上し、font snapshotやoutline全体のmanaged容量はこの数値に含めない。

## 再現

通常のRelease sampleビルド後、PowerShellで実行する。マウス操作は不要で、sampleの診断処理がカメラ操作を注入する。

```powershell
$env:LUMYTE_MAP_TEXT_RENDERER='Compare'
$env:LUMYTE_FILL_BACKEND='Direct3D12'
$env:LUMYTE_GLYPH_PROFILE_ONLY='0' # 文字のみは1
& samples/Lumyte.Maps.Sample/bin/Release/net10.0/Lumyte.Maps.Sample.exe `
  headless --openfreemap --font C:/Windows/Fonts/meiryo.ttc `
  --map-detail Dense --scene-viewport-profile artifacts/text-packets-comparison
```

各方式の`results.json`、`gpu.jsonl`、`final.png`と、共通の`fixture.json`を出力する。再実行時は新しい出力先を使う。

今回のraw出力は作業環境の`C:/src/Lumyte/artifacts/text-unicode-fixed-full-20261211`と`C:/src/Lumyte/artifacts/text-unicode-fixed-text-20261211`に保存した。raw artifactはGitへ含めない。

## 検証

Drawing2D CPU 554件、Text CPU 10件、Parley CPU 119件、Map Session CPU 103件、実Direct3D12のScene raster GPU 3件が通過。TTCを二つの異なるfamilyから組み立て、shapingと範囲生成が常に先頭faceを選ぶ回帰テストを含む。GPUテストは異なる二文字が同じ範囲テクスチャを使うこと、部分転送、hole、halo、path混在、pan、context閉鎖後の既存Scene描画を確認する。
