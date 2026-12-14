# 仮想スクロールのMap適用と測定

## 実装と測定条件

2026-12-07に`Lumyte.Virtualization`を実装し、Mapのtile×styleのCPU描画内容へ適用した。可視、先行準備、保持の領域を分け、位置の変更から内容の識別を独立させる。取得済みデータのleaseは既存Mapが所有し、命令と解析は汎用cacheで保持する。

主な構成は次のとおりである。

- 不変のキーとrevision、分割layout検索、可視snapshotのleaseを持つ。
- 可視内容を優先して非同期構築し、周辺内容は描画せずに準備する。
- 常駐bytes、構築予約、項目数、同時実行数を制限する。
- Drawing2Dの共有owner追跡を接続し、共通の形状と解析を一度だけ計上する。
- 待機、失敗、予算不足を区別し、Mapの失敗と予算不足は通常記録へ戻す。
- labelの内容cacheと全画面の衝突判定は既存の経路を使う。

ハードウェアと表示条件は以下のとおりである。

| 項目 | 条件 |
| --- | --- |
| GPU | NVIDIA GeForce RTX 4080 SUPER |
| Backend | Wgpuの実画面、1536×1152、DPI 1 |
| 描画 | GpuScanline、strokeはGpuPatches、逐次準備2ms |
| 地図 | OpenFreeMapの登録済み東京75 endpoint、zoom 12〜14 |
| 内容 | Dense、日本語font、静止時約314〜326label |
| 入力 | 診断APIから同一の論理カメラ経路を実行する |
| CPU | `Map.Advance`と`Map.Record`を個別に計時する |
| GPU | Wgpu encoderのpass timestamp合計を使う |

各phaseは60stepで、静止、小移動、最大768pxの往復移動、zoom 14→13→14、復帰後の静止を測る。step間に16msの待機を置くが、実際の表示周期を16msへ固定する保証ではない。各phase後はCPUの可視待機と実際のGPU準備完了を待ち、次へ進む。

## 64MiBの比較

以下はMapの`Advance + Record`の中央値とp95で、単位はmsである。従来経路は`baseline-1`、仮想化は`virtual-final-1`の結果を使う。

| 条件 | 従来 中央値 / p95 | 仮想化 中央値 / p95 |
| --- | --- | --- |
| 初期静止 | 3.123 / 10.853 | 3.308 / 13.640 |
| 小移動 | 2.691 / 4.153 | 3.180 / 15.266 |
| タイルをまたぐ移動 | 3.670 / 12.474 | 3.007 / 8.860 |
| zoom | 0.508 / 3.142 | 0.912 / 23.393 |
| 復帰後の静止 | 2.440 / 3.833 | 1.927 / 3.316 |

移動後の静止とタイル移動では中央値が下がった。一方、初期静止と小移動には管理費用が加わり、zoomのp95は悪化した。64MiBでは可視の19〜44定義が構築予算へ収まらず、通常記録へ戻っているため、すべての内容をcacheから供給できる条件ではない。

小移動と静止の60stepでは、新しい仮想内容の構築と退避は0だった。タイル移動では構築50、退避49が増えた。復帰後の命令・解析cacheは従来約64.0MiB、仮想化約63.7MiBであり、原データ、font engine、GPU資産の使用量はこの値に含まれない。

## 256MiBの比較

両経路へ同じ256MiBを指定し、同じ経路を実行した。以下もMap CPUの中央値とp95で、単位はmsである。

| 条件 | 従来 中央値 / p95 | 仮想化 中央値 / p95 |
| --- | --- | --- |
| 初期静止 | 2.054 / 5.384 | 1.818 / 4.943 |
| 小移動 | 1.545 / 2.059 | 1.637 / 2.114 |
| タイルをまたぐ移動 | 1.803 / 2.772 | 1.826 / 4.349 |
| zoom | 0.568 / 3.196 | 0.708 / 3.137 |
| 復帰後の静止 | 1.505 / 2.435 | 1.484 / 2.358 |

可視の予算不足は0となり、小移動では新しい構築と退避が発生しなかった。タイル移動では24定義を構築し、退避は0だった。初期静止の仮想管理時間は中央値0.009ms、復帰後は0.073msで、残りの大部分はMapの命令記録にかかっている。

復帰後の命令・解析cacheは従来約248.1MiB、仮想化約250.4MiBだった。予算を増やしても画面全体のlabel候補検索、衝突判定、配置instanceの記録は必要であり、Map CPU全体の改善は小さい。

## GPUと表示完了

復帰後の静止状態のGPU timestamp中央値は以下のとおりである。hostの単一render passを除き、複数passを持つMap preview encoderを集計した。

| 予算 | 従来 GPU | 仮想化 GPU |
| --- | --- | --- |
| 64MiB | 12.858ms | 12.290ms |
| 256MiB | 13.793ms | 13.409ms |

GPU実行時間に大きな変化はない。今回の汎用化は需要管理とCPU内容cacheを変更しており、可視になった形状のGPU走査線処理を省く方式ではない。

256MiBの復帰後は、仮想化のpreview命令記録中央値が7.10ms、submit後の完了待ちが19.74ms、preview全体が26.81msだった。完了待ちにはGPU実行に加えてqueueとCPUへの完了通知が含まれ、GPU timestampへ加算する値ではない。Map CPU、UIの記録、presentation全体を含むFPSとも区別する。

追加の`Map.Record`プローブを外した通常起動でも、256MiB、314labelの静止状態をEventPipeで4秒採取した。採取した138frameはすべてCompleteで、uploadは0byteだった。中央値は2D準備0.0038ms、GPU命令記録7.33ms、submit後の完了待ち17.79ms、preview全体25.16msで、全体のp95は26.98msだった。

通常起動の採取ではファイルへのGPU timestamp出力を無効にし、CPU側のイベントだけを記録した。GPU単体の時間は上の別採取値を使う。可視内容が完成していてもpreviewのwall timeが16.67msを超えており、残る主な費用は2D準備後の命令記録とGPU完了待ちである。

連続移動の途中ではGPUの一部単位が未完了のframeが多い。例えば64MiBのタイル移動では、sampleした37frameのうち完全なframeは2だった。移動中のGPU時間が低くても、完成した同じ内容を短時間で描けたことを意味しない。60fpsの完全表示の維持は達成していない。

大移動、zoom 12／13／14、登録範囲外、復帰を含むnavigation-checkの7状態は、いずれも最終的にPending／Deferred／Failedが0、Completeがtrueとなった。保存した実画面では、以前のような恒久的なタイル状の欠落がないことを確認した。

## 制約と次の改善対象

実ネットワークと実画面で各条件を一回ずつ測定した。label catalogは先着4096件の上限を持ち、先行取得によって選ばれる名前が変わるため、実際のlabel件数は完全には一致しない。差が小さい条件の数%の変化を、統計的な改善として断定しない。

診断中は通常のUI描画に加えて計測用の`Map.Record`も実行する。そのためpreviewのwall timeから実際のpresentation FPSを算出しない。GPU timestampとMap CPU呼び出しの測定範囲を分けて評価する。

optionalなtext内容の構築には、従来からの`Text command construction exceeds its CPU reservation.`が残る。表示は通常記録で継続するが、文字内容をすべて事前準備できた測定ではない。次の改善対象は、labelの細かい共有単位、可視内容の構築に必要な一時予約の削減、CPUのGPU命令記録とsubmit待ちである。

## 検証と再現

汎用層15件、Map CPU回帰95件が通った。周辺内容を画面に追加せず準備すること、スクロール中に同じ作業をやり直さないこと、古いrevisionの結果破棄、共有ownerの計上、snapshot使用中の退避、取消と遅延完了の回収を確認した。

サンプルの`--virtual-scroll-profile <output.json>`を`desktop --fill-method GpuScanline`と組み合わせる。`LUMYTE_VIRTUAL_SCROLL=0`が従来経路、`1`が仮想化経路である。GPU timestamp機能はサンプルがdevice生成前に有効化し、phase別の`.gpu.jsonl`を保存する。

このworkspaceでの成果物は`C:/src/Lumyte/artifacts/virtual-scroll-measurements`にある。比較元は`baseline-1.json`、`baseline-256.json`、最終候補は`virtual-final-1.json`、`virtual-256.json`である。`summarize.py`と`summary.json`に集計を、`navigation/navigation.json`とPNGに表示完了の検証を残した。開発途中の`virtual-1`と`virtual-2`は最終値へ含めない。

通常起動の静止採取は`live-steady.nettrace`と`live-steady.json`、実画面は`live.png`に保存した。最後の寿命管理と再入防止の検証を通した実行ファイルを使っている。

## 大きなパンを繰り返す場合のクラッシュ修正

準備済みタイルを画面外へ再投影するGPU回帰テストで、実画面の終了ログと同じ`End the pass before disposal.`を再現した。現在のclipがviewportと交差しなくなると、空のscissorをresolve passへ渡していた。backendがその描画状態を拒否した後もpassが開いたままで、command bufferの解放時の例外が元の原因を隠していた。

空の再投影clipはGPU記録前に除外し、タイル資源と未転送データは復帰時のために保持する。描画しない単位をVisible／Fallbackへ加算しない。GPU走査線のcomputeとresolve passは例外時にもfinallyで閉じる。

回帰テストは正負4096×2048pxの移動と、viewportの上下左右へちょうど接する位置を含む24回の往復を行う。画面外では背景だけが描かれ、復帰時には準備済みの元画像と完全一致することを確認した。既存の逐次準備・再投影テストと合わせてGPU2件、Map CPU95件が通った。

実画面のストレス再生には`LUMYTE_MAP_PAN_STRESS=16`と`--navigation-check <directory>`を使う。8回の大きなパンを一組として16組、計128回を診断APIから注入し、その後にzoom 12／13／14、登録範囲外、復帰も検査する。通常のnavigation-checkは環境変数を指定しなければ従来の7状態を維持する。

64MiBと256MiBの両方で128回の連続パンを完走した。各8状態がすべてCompleteで、Pending／Failedは0、取得失敗も0だった。256MiBの修正版は検証後も起動したままにし、例外ログが空であることを確認した。

終了ログと再現・修正後のテストログは`C:/src/Lumyte/artifacts/pan-crash-check`および`maps-live-profile/pan-crash-*.log`に保存する。ストレス再生のJSONと画面は`pan-crash-check/cache64`と`cache256`へ保存する。
