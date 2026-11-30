# Graphics Pipeline設計の案内

共通の全体判断、計画の二形式、六つの機能契約、二つのfrontend変換を案内する。実装完了や性能測定の報告ではない。

## 読む順序と機能別の入口

1. [全体の統合判断](adr/graphics/GRAPHICS-0046-unified-graphics-execution.md#責務と全体図): 共通GPU計画とowner、入口の意味論を分ける理由。
2. [型付きPipeline](adr/graphics/GRAPHICS-0049-typed-pipeline-contracts.md#利用者の変更前変更後): CPUだけの構築からcontext・lease・予算へ。
3. [テンプレート形式と即時宣言形式](adr/graphics/GRAPHICS-0055-planning-forms.md#二形式の合流と混在): 定義の再利用、frameごとの宣言、共通計画への合流。
4. [GPU計画とbinding](adr/graphics/GRAPHICS-0050-common-gpu-planning.md#利用者の変更前変更後): symbolic recipe、資源version、物理露出、native Prepare/Record。
5. [画像効果](adr/graphics/GRAPHICS-0051-image-effect-lowering.md#効果の解析と一回のlower): ROI・色のAnalyzeと単一Lower。
6. [frame実行と寿命](adr/graphics/GRAPHICS-0052-frame-execution-lifetime.md#frameごとの一回限りの実行): 一回claim、CPU/GPU区間、exportとcache公開。
7. [共同送信とinterop](adr/graphics/GRAPHICS-0053-submission-interop.md#直接command-bufferと共通計画の共存): direct/structured混在、manifest、ticket、receiptと回収。
8. [表示host loop](adr/graphics/GRAPHICS-0054-graphics-host-loop.md#ゲームループへの組込み): 有限slot、pump、Present、障害・終了時の回収。
9. [RenderGraph変換](adr/graphics/GRAPHICS-0047-rendergraph-pipeline-lowering.md#決定): 同frameの宣言viewとImport/Invoke/AppendEffect/Export。
10. [2D入力変換](adr/graphics/GRAPHICS-0048-drawing2d-pipeline-lowering.md#決定): CPU記録からdecoder、任意IR、順序付き結果とbatchへ。

## 正規所有者と依存

| 判断・公開型の所有 | 正規文書 | 利用する境界と依存 |
| --- | --- | --- |
| 全体の責務・共通owner・frontendとの結合境界 | GRAPHICS-0046 | 個別公開型の宣言は持たない |
| Stage/Factory/Processor、1〜6入力visitor、Graph/Then/Build、一般lease・schema契約 | GRAPHICS-0049 | Lumyte.Pipelines、Lumyte.Pipelines.Execution。Graphics/native hostに依存しない |
| template／即時宣言の選択・混在・Build/Declare/Compileの境界 | GRAPHICS-0055 | 呼出しと評価時期の整理。公開型の正規宣言は追加しない |
| GraphicsPlanBuilder、GraphicsStageCapabilities、PlanImage/Buffer/Value、recipeとbinding | GRAPHICS-0050 | 型付きCore契約を利用し、frame compilerへ有限宣言を渡す |
| ImageEffectDefinition・Unary/Binary・Effects・EffectLoweringContext | GRAPHICS-0051 | Analyzeの確定結果を共通GPU宣言へLowerする |
| GraphicsDeviceSession/FrameScope、Template、Compiled/Prepared/Execution、ImageExport family | GRAPHICS-0052 | 共通GPU宣言を実行。GraphicsExecutionModuleの正規宣言もここが持つ |
| GraphicsSubmissionBatch、DirectSegmentSource、Interop lease/version、ticket/receipt | GRAPHICS-0053 | 同sessionのidentity・owner台帳、frameのone-shot権を利用する |
| slot・simulation・event snapshot・phase pump・shutdown | GRAPHICS-0054 | 上記実行・送信型を使うアプリの消費者例。型の再宣言はしない |
| RenderGraph宣言から共通計画への変換 | GRAPHICS-0047 | Lumyte.Graphics.RenderGraph |
| 入力arena・directory・route・decoder・packet・結果・Renderer | GRAPHICS-0048 | Lumyte.Graphics.Drawing2D、Lumyte.Graphics.Drawing2D.RenderGraph |

namespaceだけでなく型単位で正規宣言を分ける。共有型を引数・結果として使う消費者例は別の宣言所有者ではない。各ADRは必要な所属・能力・失敗・寿命の条件を本文内で説明する。固定基準コミットに新規文書が存在しないため、ADR本文には相互参照を置かず、この案内で現在の構成を示す。

## 元の節から探す

| 元のGRAPHICS-0046の節・契約 | 現在の所有 |
| --- | --- |
| Pipelineの型と所有契約、context反変性、lease・予算・非同期失敗 | [型付き契約](adr/graphics/GRAPHICS-0049-typed-pipeline-contracts.md#pipelineの型と所有契約) |
| templateの定義保存・挿入、直接宣言との合流と評価時期 | [計画の二形式](adr/graphics/GRAPHICS-0055-planning-forms.md#定義展開実行の境界) |
| Pipeline直接構築、資源version、引数登録、native準備 | [共通GPU計画](adr/graphics/GRAPHICS-0050-common-gpu-planning.md#共通gpu計画と資源binding) |
| 画像効果作者の変更前後と一回のLower | [効果](adr/graphics/GRAPHICS-0051-image-effect-lowering.md#利用者の変更前変更後) |
| CPU/GPU混在、compile/prepare区間、一回実行、通常・高度export、cache | [実行と寿命](adr/graphics/GRAPHICS-0052-frame-execution-lifetime.md#cpuとgpuを混在させた場合の変換) |
| direct共存、混在描画例、buffer後継version、共同receipt | [interop](adr/graphics/GRAPHICS-0053-submission-interop.md#直接command-bufferと共通計画の共存) |
| ゲームループ、RetireSlot、surface pin、Dispose失敗再試行 | [host loop](adr/graphics/GRAPHICS-0054-graphics-host-loop.md#ゲームループへの組込み) |
| Graph・ぼかし・二画像合成とGraph直接変換 | [Graph](adr/graphics/GRAPHICS-0047-rendergraph-pipeline-lowering.md#利用者の変更前変更後) |
| 2D入力、分岐・再利用、11 leaf、directoryと有限予算 | [2D](adr/graphics/GRAPHICS-0048-drawing2d-pipeline-lowering.md#2d入力とpipeline内の分岐再利用) |

一般bundleの64子制限と専用directoryの全走査、外部readerのある中間version、whole-table物理露出、取消し・受理不明の隔離を維持する。共有ゲームループはraw・Graph・2Dを使うアプリ例であり、frontend固有APIの所有を共通基盤へ戻すものではない。
