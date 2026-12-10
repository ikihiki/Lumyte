# 動的形状の描画方式の比較

2026-12-06時点の調査と設計案。通常のGPU三角形描画、GPUパッチ展開、Sparse Stripsを道路strokeで試作し、[3方式の比較結果](../performance/drawing2d-three-stroke-methods.md)へ記録した。被覆生成をGPUへ移す[compute方式の測定](../performance/drawing2d-compute-stroke-method.md)も追加した。曲線処理から全体をGPUへ移す方式とfill全体の置換は未実施である。公開入力はパスとstyleを基本とし、内部の三角形化は許可する。[責務分担のADR案](../adr/graphics/GRAPHICS-0075-dynamic-shape-rendering.md)とは分けて、外部実装の調査と検証方針を記す。

## 現在の課題

現在も地図は`StrokePath`を渡し、Drawing2D内部が道路を三角形へ展開する。問題は公開入力に三角形を要求していることではなく、形状の再準備と破棄の費用、およびfragmentで候補三角形の内外を評価する費用である。公開APIをパスのまま保つだけでは、これらの費用は解消しない。

今回の実アプリの短時間プロファイルでは、描画準備が平均約467ms、うち描画データ生成などの合計が約406ms、引数のmaterializeが約55msだった。全準備完了15件と生成区間42件の合計から求めた値であり、個々の形状の平均とは異なる。GPU pass合計は平均約43msだった。計測負荷、起動時の準備、少ないフレームを含むので、候補方式の採否を決める性能値としては使わない。

## 比較する方式

| 方式 | 内部で持つもの | 期待する効果と懸念 |
| --- | --- | --- |
| 保持した形状を通常のGPU三角形描画で処理 | 局所座標のメッシュ、境界のAA情報 | 毎画素の三角形探索を避けられる。strokeの自己重なりや境界のcoverageを正しく合成する設計が必要 |
| パスからGPU向けパッチを作る | 制御点、線幅、capとjoin、GPU展開情報 | CPUの大量の頂点生成を減らせる。曲線の精度、頂点数、非等方変換と機能差を評価する |
| Sparse Strips | 線分、画面上のtile、境界coverage、水平区間 | 完全な内側をコンパクトに表せる。CPUの前処理とパン時の境界データ再生成が課題 |
| compute中心のtileラスタライズ | パス、辺、tile別候補と描画順 | 動的形状の処理をGPUへ移せる。中間容量、候補の集中、順序とメモリ上限が課題 |
| 線分・曲線の解析的なcoverage評価 | 中心線、接合部、端点のパラメーター | 道路に合う可能性がある。細い線、鋭角、自己重なりを扱い、複雑なfillとは分けて評価する |

「通常のGPU三角形描画」はGPUのラスタライザーを使う方式であり、現在のfragment内での候補三角形探索と区別する。通常のアルファブレンドで道路の各三角形をそのまま描くと、joinなどの重なりが濃くなる場合があるため、それだけで置き換えは完了しない。

## 一次資料から確認した事実

### VelloのSparse Strips

Velloの公式アーキテクチャは、パスをCPUで線分化し、tileと水平なstripへ整理する方式を説明している。境界で必要なcoverageと内部のコンパクトな表現を使い、CPUとGPUの実装で前処理を共有する。現在のVello GPUはCPUで前処理を行い、computeを必須にせずGPUでラスタライズと合成を行う。[公式アーキテクチャ](https://github.com/linebender/vello/blob/main/ARCHITECTURE.md)

公式実装の`StripGenerator.generate_stroked_path`は、strokeの処理で線分を生成してからtileとstripへ進む。したがって、CPUでのstroke処理が不要になる方式としては扱わない。[公式ソース](https://skia.googlesource.com/external/github.com/linebender/vello/+/refs/heads/main/vello_common/src/strip_generator.rs)

本案件では、中間データの肥大化と毎画素の形状探索を減らす候補と推測する。パンで変わる画面上のstripを、そのまま局所座標の形状として保持することはできない。

### Velloのcompute方式

Velloの公式READMEは、Sparse Strips系とcompute中心の研究実装を区別している。compute実装は描画処理の大部分をGPUへ移すが、実験的な位置付けである。導入や性能の保証はこの調査からはできない。[公式README](https://github.com/linebender/vello/blob/main/README.md)

公式の`flatten.wgsl`では、曲線とstrokeを扱い、線分の出力bufferを使う。GPU内でのパス処理を検討するための具体的な参照となる。[公式シェーダー](https://raw.githubusercontent.com/linebender/vello/main/research/vello_shaders/shader/flatten.wgsl)

### Riveのパッチ方式

Riveの開発者資料は、GPUでのパッチ展開とpixel local storageでのcoverageの累積を説明している。CPU側での三角形化を避ける具体例だが、同じ単一pass構成をLumyteの全バックエンドで使えることを意味しない。[Khronos掲載の開発者資料](https://www.khronos.org/assets/uploads/developers/presentations/Rive.pdf)

本案件では、stroke全体をCPUで多数の三角形へ展開する代わりに、小さなパラメーター列を渡す候補と推測する。pixel local storage相当の機能、描画順、coverage合成の代替方法を確認してから評価する。

## 提案する比較の進め方

公開APIを追加する前に、同じ`Path2D`、`StrokeStyle2D`、paintを入力する内部方式として比較する。最初の対象は道路strokeとし、水域のfillは穴とfill ruleの意味を維持する独立した測定対象にする。形状ごとに方式を使い分けても、公開入力や描画順は変えない。

最初の比較は、保持したメッシュを通常のGPUラスタライザーで描く方式と、パラメーターからGPUで展開する方式を軸にする。これは推奨する比較順であり、既定方式の採用ではない。Sparse Stripsはfillを含む汎用方式として、compute方式はCPU前処理が残る場合も含めた候補として評価する。

方式の比較と同時に、以下の共通条件を満たす。

- パスのidentity、形状style、paint、配置、clipを区別する。
- 局所座標の入力と形状データは保持し、パンで全体を再生成しない。
- 画面座標のtileやcoverageは、画面依存データとして必要な部分を更新する。
- GPUの形状bufferと関連付けを保持し、使用中データは上書きしない。
- 最終的な地図タイルの画像cacheは使わず、毎フレーム形状を描く。

## 検証条件

同じ可視タイル、style、フォント、画面の物理pixel数、DPIを固定する。タイル到着前後と初回準備は別に測り、準備後の静止と継続ドラッグを両方測る。ドラッグは診断APIの固定入力を繰り返し、60回の入力注入と60フレームの完成を混同しない。

入力の時刻、frame完了時刻、CPU工程、GPU timestamp、転送byte数、割当byte数、再生成回数、保持容量を記録する。計測器なしのframe pacingも確認する。採択の目標は静止・ドラッグの両方で16.67msの期限を守ることであり、平均だけでなく最大値、p95、p99と期限超過件数を報告する。有限の試験からあらゆる入力での保証を主張しない。

画質試験には半透明strokeの自己重なり、異なるpaintの重なり順、capとjoin、鋭角、極短線、穴、NonZeroとEvenOdd、clip、半画素移動、反転、DPIを含める。旧方式の16点サンプルと新しい解析的なAAは必ずしも同一画素にならないため、アルゴリズムを採用する前に独立した参照画像と許容誤差を定める。

予算不足や巨大な形状で中間bufferがあふれる条件も試す。上限超過を描画欠落として隠さず、容量を制限できる処理単位と明示的な失敗を設計する。性能、品質、対応環境を測るまでは、どの候補も60fps達成済みとは扱わない。

## 初期実装

`PathBuilder2D.Build(PathOptimizationHints2D)`で`ReuseGeometry`と`PreferLowPreparationCost`を任意に指定できる。最初のヒントはrenderer所有の8MiB上限のCPU stroke cacheへ接続し、後者は固定record経路のstrokeに線分・円・join三角形を使う内部方式へ接続した。custom rendererなどではヒントを無視できる。ヒントなしの記録APIと、従来形式の処理経路は維持する。

直線部分は2枚の三角形にせず、端点と半径で保持する。round capとround joinは円の内外を判定し、buttとsquare cap、miterとbevel joinも扱う。単一stroke内は16サンプルごとにcoverageの和集合を作ってからpaintを適用する。画面上では互いに重ならない16pixel領域へ候補を整理し、同じ画素を複数回paintしない。

マップは破線以外で単色paintのパスをタイル内の局所座標にし、表示位置をCanvasの変換へ分離した。同じズームでは不変パスを再利用し、ズームが変わった場合は画面上の線幅を維持する局所パスを更新する。gradientや画像paintは既存のviewport座標を維持し、今回のマップ側のパス共有には含めない。入力パスの保持はsession全体で`MaxRecordingCpuBytes / 4`か16MiBの小さい方を上限とし、タイルの返却とズーム変更で関連分を破棄する。この予算は既存のdecoded tile保持予算とは別である。

これによりCPUの形状展開を減らせるが、GPUバッチ、画面上の分割、引数テーブルまで全面的に再利用する実装ではない。この経路とは別に3方式の比較用rendererを追加した。roundの解析的評価は従来の多角形近似と境界画素が変わり得るため、円と線分の独立したcoverage計算でも検証する。

## 領域分割の比較実装

比較用rendererに物理64pixelを基本とする形状ごとの領域索引を追加した。各領域の候補だけを描き、非重複の領域を元のstroke順に合成する。索引は平行移動に依存せず、作業bufferとバインド情報も再利用する。性能と制約は[領域分割の測定結果](../performance/drawing2d-stroke-regions.md)に記録する。既定rendererへはまだ切り替えていない。

## パン時の配置保持

比較用rendererで、配置とGPUの候補リストを保持する。ラスタ描画は入力形状の全領域を保持し、距離に依存した再配置を省略する。画面外の領域はGPUで、不可視のページはCPUでも除外する。computeは画面周辺64pixelの候補を保持し、範囲外の移動では再構築する。形状ごとの変換・色・clipだけを部分転送する。条件、測定値、未達の項目は[配置保持の検証](../performance/drawing2d-stroke-placements.md)に記録する。

## 方式固有の追加最適化

CPU三角形のGPUデータ圧縮、GPUパッチの円周座標共有、被覆resolveの読取り削減、CPU被覆の区間イベントと矩形の合併、computeの16pixel単位の候補整理を比較実装へ追加した。[4方式の個別最適化の測定](../performance/drawing2d-stroke-method-tuning.md)で、同じ入力と変更前の経路を使って評価する。
