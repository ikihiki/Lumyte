# Graphics Pipeline設計の案内

独立して採否を判断する三つの責務を案内する。実装完了や性能測定の報告ではない。

## 読む順序と正規所有者

1. [共通型と実行基盤](adr/graphics/GRAPHICS-0046-unified-graphics-execution.md#決定): 型付きStage、context、Host/Device、共通GPU計画、実行と回収。
2. [RenderGraphの変換](adr/graphics/GRAPHICS-0047-rendergraph-pipeline-lowering.md#決定): 同frameの宣言viewとImport/Invoke/AppendEffect/Export。
3. [2D入力の変換](adr/graphics/GRAPHICS-0048-drawing2d-pipeline-lowering.md#決定): CPU記録からdecoder、任意IR、順序付き結果とbatchへ。

| 判断・APIの所有 | 正規文書 | 主な境界 |
| --- | --- | --- |
| 一般DAG・context・lease・schema・factory/processor・1〜6入力visitor | GRAPHICS-0046 | Lumyte.Pipelines、Lumyte.Pipelines.Execution |
| 資源version・binding・native Prepare/Record・receipt・interop・Present・回収 | GRAPHICS-0046 | Lumyte.Graphics.Planning、Lumyte.Graphics.Abstractions |
| 効果のAnalyze/Lower・単項/二項Stage | GRAPHICS-0046 | Lumyte.Graphics.ImageEffects |
| Graph宣言から共通計画への変換 | GRAPHICS-0047 | Lumyte.Graphics.RenderGraph |
| 入力arena・codec・directory・route・decoder・packet・結果・Renderer | GRAPHICS-0048 | Lumyte.Graphics.Drawing2D、Lumyte.Graphics.Drawing2D.RenderGraph |

共通型は各frontendの引数・結果として利用するが、正規API宣言は重複させない。各ADRは必要な所属・所有・失敗の契約を本文内で説明する。固定基準コミットに相互の新規文書が存在しないため、ADR本文に相互参照や後継予告を置かず、この案内で現在の構成を示す。

## 節の移動と維持範囲

| 元のGRAPHICS-0046の節・契約 | 現在の所有 |
| --- | --- |
| 利用者の変更前後のGraph・ぼかし・二画像合成 | [Graphの変更前後](adr/graphics/GRAPHICS-0047-rendergraph-pipeline-lowering.md#利用者の変更前変更後) |
| RenderGraphを直書きした場合の変換 | [Graph直接変換](adr/graphics/GRAPHICS-0047-rendergraph-pipeline-lowering.md#rendergraphを直書きした場合の変換) |
| 2D入力とPipeline内の分岐・再利用、その全下位節 | [2D入力](adr/graphics/GRAPHICS-0048-drawing2d-pipeline-lowering.md#2d入力とpipeline内の分岐再利用) |
| 画像効果と2D記録の内部変換の2D変更前と11 leafの比較 | [2Dの変更前後](adr/graphics/GRAPHICS-0048-drawing2d-pipeline-lowering.md#利用者の変更前変更後) |
| decoder・背景入力・正規化・入力bundleと展開・2D経路・batch・画素・CPU viewとdirectoryの受入条件 | [2Dの結果と影響](adr/graphics/GRAPHICS-0048-drawing2d-pipeline-lowering.md#結果と影響) |
| 2Dの単型強制・type別global sortの代替案 | [2Dの代替案](adr/graphics/GRAPHICS-0048-drawing2d-pipeline-lowering.md#検討した代替案) |
| Pipeline直接構築、CPU/GPU多epoch、効果の単一Lower | [共通の決定](adr/graphics/GRAPHICS-0046-unified-graphics-execution.md#決定) |
| 資源version、物理binding、native準備、one-shot、直接command共存、ゲームループ、完了・cache・退役 | [共通の決定](adr/graphics/GRAPHICS-0046-unified-graphics-execution.md#決定) |

共有ゲームループにはraw・Graph・2Dが同居する消費者例を残す。これはDrawing固有APIの所有やroute設計を共通基盤へ戻すものではない。例で使うscene、route、renderer等はアプリ側で構築・保持する部品である。一般bundle64、専用directoryの全走査と有限予算、65画像と1000命令の境界、外部readerのある中間version、backend/family別のordering証明、取消し・受理不明の隔離と回収の保証は縮小しない。
