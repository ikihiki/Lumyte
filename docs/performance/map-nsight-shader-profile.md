# Map GPU走査線のNsightシェーダープロファイル

RTX 4080 SUPER / Direct3D12 / GpuScanline / MTSDF、Meiryo、Dense、
1536×1020のMap診断をNsight Graphics 2026.4.1で取得した。

## 取得条件

通常権限ではGPUカウンターへのアクセスが拒否されたため、計測スクリプトを
管理者として実行した。NVIDIA Control Panelの全ユーザー許可設定は変更していない。
同じGPUの重複DXGIアダプター検出には、Nsightが案内した
`GPUTRACE_D3D12_REDIRECT_DUPLICATE_DXGI_ADAPTER=1`を計測プロセスだけに設定した。

Adaの`Top-Level Triage`でReal-Time Shader Profilerを有効にした。
最初に使用した`Async Compute Triage`はPC sampling非対応であり、以下の分析には使用しない。
取得はsubmit 900後から約984 ms、警告0件、PCサンプル4,510,913件。
Presentしない診断なので、レポートの合成フレーム数1はアプリの1フレームを意味しない。
ドライバー617.14、GPUクロックはNsightのBase固定。

走査線computeだけ、最適化を維持したSlangの`-g3`でDXILにソース情報を埋め込んだ。
通常のDLLとリソースは取得後に復元した。実GPUのSceneテスト7件はこの診断DLLでも成功した。
コード生成条件が異なるため、これは通常ビルドとの速度比較ではない。

## 結果

走査線computeは3,224,121サンプル、全体の71.47%だった。
以下はそのcompute内のサンプル構成比。

| 理由 | 比率 | 解釈 |
| --- | ---: | --- |
| Barrier | 46.79% | スレッドグループ内の同期待ち |
| Wait | 22.02% | 固定遅延の実行依存待ち |
| Long Scoreboard | 8.93% | 長いレイテンシーを伴うメモリー依存 |
| Selected | 7.67% | 実行に選択されたサンプル |
| Branch Resolving | 4.79% | 分岐解決待ち |
| Short Scoreboard | 3.93% | 短いレイテンシーの依存待ち |

BarrierはD3D12のリソースbarrierではなく、computeグループの同期である。
WaitもCPU待ちではない。PCサンプルの割合をGPU実行時間の割合には変換できない。
SASSカウンターは取得できておらず、レポート中の命令数やactive threadsの0を
実測のゼロと解釈してはいけない。

ソース対応では、4本のサンプル行ループの54行に全体の18.13%、
bitonic sortの85行に8.54%、87行に7.08%が対応した。
それぞれのサンプルのBarrier比率は96.52%、85.59%、72.04%。
最適化済みコードでは同期命令がループ先頭行などに対応するため、
ループヘッダーの算術だけが高コストという意味ではない。

## 改善の優先順位

128スレッドで1行を処理する方式の、ソートとprefix sumの同期回数を減らし、
交差点数に応じた処理分担と長い区間の書き込み負荷の偏りを調べる。
メモリー依存も残るが、この取得だけではVRAM帯域飽和を判断できない。
今回アルゴリズムの変更はしていない。

先の[GPU区間時間計測](map-gpu-scope-profile.md)では反復パン時の
走査線computeが平均25.378 ms、GPU全体39.186 msだった。
別の計測であり、今回のPCサンプル比率を掛けて待ち時間を算出してはいけない。

集計値は[data/map-nsight-shader-profile-20261212/summary.json](data/map-nsight-shader-profile-20261212/summary.json)。
167 MBの生トレースはローカルの
`C:/src/Lumyte/artifacts/map-nsight-20261212/run-20261212-014603/capture/`に保持している。
