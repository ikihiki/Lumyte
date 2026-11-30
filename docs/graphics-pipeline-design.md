# Graphics Pipeline設計の案内

共通コンパイル結果、即時宣言、テンプレートの順に読み、その後で全体判断と個別機能・frontend変換へ進む。実装完了や性能測定の報告ではない。

## 読む順序と機能別の入口

1. [共通コンパイル結果](adr/graphics/GRAPHICS-0055-compiled-plan-result.md#結果の二つの水準): 両形式の出力、固定した計画と遅延値、所有と実行への受渡し。
2. [即時宣言形式](adr/graphics/GRAPHICS-0056-immediate-planning.md#直接宣言から結果への変換): frameごとに直接組み立て、同じCompiledGraphicsPlanを生成する。
3. [テンプレート形式](adr/graphics/GRAPHICS-0057-template-planning.md#定義からframe結果への変換): Buildした算法を毎frameへDeclareし、同じ結果を生成する。
4. [全体の統合判断](adr/graphics/GRAPHICS-0046-unified-graphics-execution.md#責務と全体図): 共通GPU計画とowner、入口の意味論を分ける理由。
5. [型付きPipeline](adr/graphics/GRAPHICS-0049-typed-pipeline-contracts.md#利用者の変更前変更後): CPUだけの構築からcontext・lease・予算へ。
6. [GPU計画とbinding](adr/graphics/GRAPHICS-0050-common-gpu-planning.md#利用者の変更前変更後): symbolic recipe、資源version、物理露出、native Prepare/Record。
7. [画像効果](adr/graphics/GRAPHICS-0051-image-effect-lowering.md#効果の解析と一回のlower): ROI・色のAnalyzeと単一Lower。
8. [frame実行と寿命](adr/graphics/GRAPHICS-0052-frame-execution-lifetime.md#frameごとの一回限りの実行): 一回claim、CPU/GPU区間、exportとcache公開。
9. [共同送信とinterop](adr/graphics/GRAPHICS-0053-submission-interop.md#直接command-bufferと共通計画の共存): direct/structured混在、manifest、ticket、receiptと回収。
10. [表示host loop](adr/graphics/GRAPHICS-0054-graphics-host-loop.md#ゲームループへの組込み): 有限slot、pump、Present、障害・終了時の回収。
11. [RenderGraph変換](adr/graphics/GRAPHICS-0047-rendergraph-pipeline-lowering.md#決定): 同frameの宣言viewとImport/Invoke/AppendEffect/Export。
12. [2D入力変換](adr/graphics/GRAPHICS-0048-drawing2d-pipeline-lowering.md#決定): CPU記録からdecoder、任意IR、順序付き結果とbatchへ。

## 正規所有者と依存

| 判断・公開型の所有 | 正規文書 | 利用する境界と依存 |
| --- | --- | --- |
| 全体の責務・共通owner・frontendとの結合境界 | GRAPHICS-0046 | 個別公開型の宣言は持たない |
| Stage/Factory/Processor、1〜6入力visitor、Graph/Then/Build、一般lease・schema契約 | GRAPHICS-0049 | Lumyte.Pipelines、Lumyte.Pipelines.Execution。Graphics/native hostに依存しない |
| 共通コンパイル結果・CompiledGraphicsPlan | GRAPHICS-0055 | 同frameの閉じた計画、上限と遅延値、Prepareへの受渡し |
| frameごとの即時宣言・Graph直書きと混在 | GRAPHICS-0056 | 共通結果を生成する呼出し順。公開型を再宣言しない |
| 不変定義のBuild・Declare・GraphicsPipelineTemplate | GRAPHICS-0057 | typed factory、毎frameの所属と展開、再利用範囲 |
| GraphicsPlanBuilder、GraphicsStageCapabilities、PlanImage/Buffer/Value、recipeとbinding | GRAPHICS-0050 | 型付きCore契約を利用し、frame compilerへ有限宣言を渡す |
| ImageEffectDefinition・Unary/Binary・Effects・EffectLoweringContext | GRAPHICS-0051 | Analyzeの確定結果を共通GPU宣言へLowerする |
| GraphicsDeviceSession/FrameScope、Prepared/Execution、ImageExport family | GRAPHICS-0052 | 共通GPU宣言を実行。GraphicsExecutionModuleの正規宣言もここが持つ |
| GraphicsSubmissionBatch、DirectSegmentSource、Interop lease/version、ticket/receipt | GRAPHICS-0053 | 同sessionのidentity・owner台帳、frameのone-shot権を利用する |
| slot・simulation・event snapshot・phase pump・shutdown | GRAPHICS-0054 | 上記実行・送信型を使うアプリの消費者例。型の再宣言はしない |
| RenderGraph宣言から共通計画への変換 | GRAPHICS-0047 | Lumyte.Graphics.RenderGraph |
| 入力arena・directory・route・decoder・packet・結果・Renderer | GRAPHICS-0048 | Lumyte.Graphics.Drawing2D、Lumyte.Graphics.Drawing2D.RenderGraph |

namespaceだけでなく型単位で正規宣言を分ける。共有型を引数・結果として使う消費者例は別の宣言所有者ではない。各ADRは必要な所属・能力・失敗・寿命の条件を本文内で説明する。固定基準コミットに新規文書が存在しないため、ADR本文には相互参照を置かず、この案内で現在の構成を示す。

## 元の節から探す

| 元のGRAPHICS-0046の節・契約 | 現在の所有 |
| --- | --- |
| Pipelineの型と所有契約、context反変性、lease・予算・非同期失敗 | [型付き契約](adr/graphics/GRAPHICS-0049-typed-pipeline-contracts.md#pipelineの型と所有契約) |
| 二形式の共通結果、固定構造・遅延値と実行境界 | [共通結果](adr/graphics/GRAPHICS-0055-compiled-plan-result.md#閉じた結果に含まれる情報) |
| 直接宣言とtyped部品の混在 | [即時宣言](adr/graphics/GRAPHICS-0056-immediate-planning.md#templateとの混在) |
| templateの定義保存・挿入と評価時期 | [テンプレート](adr/graphics/GRAPHICS-0057-template-planning.md#定義展開評価の境界) |
| Pipeline直接構築、資源version、引数登録、native準備 | [共通GPU計画](adr/graphics/GRAPHICS-0050-common-gpu-planning.md#共通gpu計画と資源binding) |
| 画像効果作者の変更前後と一回のLower | [効果](adr/graphics/GRAPHICS-0051-image-effect-lowering.md#利用者の変更前変更後) |
| CPU/GPU混在、compile/prepare区間、一回実行、通常・高度export、cache | [実行と寿命](adr/graphics/GRAPHICS-0052-frame-execution-lifetime.md#cpuとgpuを混在させた場合の変換) |
| direct共存、混在描画例、buffer後継version、共同receipt | [interop](adr/graphics/GRAPHICS-0053-submission-interop.md#直接command-bufferと共通計画の共存) |
| ゲームループ、RetireSlot、surface pin、Dispose失敗再試行 | [host loop](adr/graphics/GRAPHICS-0054-graphics-host-loop.md#ゲームループへの組込み) |
| Graph・ぼかし・二画像合成とGraph直接変換 | [Graph](adr/graphics/GRAPHICS-0047-rendergraph-pipeline-lowering.md#利用者の変更前変更後) |
| 2D入力、分岐・再利用、11 leaf、directoryと有限予算 | [2D](adr/graphics/GRAPHICS-0048-drawing2d-pipeline-lowering.md#2d入力とpipeline内の分岐再利用) |

一般bundleの64子制限と専用directoryの全走査、外部readerのある中間version、whole-table物理露出、取消し・受理不明の隔離を維持する。共有ゲームループはraw・Graph・2Dを使うアプリ例であり、frontend固有APIの所有を共通基盤へ戻すものではない。
