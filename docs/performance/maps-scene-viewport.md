# Scene所有ViewportへのMap接続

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
