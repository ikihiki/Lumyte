# Graphics Pipeline設計の案内

Coreの基礎値契約 → 共通コンパイル結果 → template → 即時構築を先に読む。これらはGraphicsを使わずCPUだけで成立する。その後にGraphics境界 → frame結果 → Graphics即時宣言 → Graphicsテンプレート宣言の特殊化を読む。その後は個別機能、frontend、表示host、全体統合へ進む。実装完了や性能の報告ではない。

## 読む順序と依存

相互参照する公開型はGraphics境界内で閉じる。次表の依存は公開契約と動作・利用例の前提を含み、同一文書内を除いて常に若い番号へ向く。

| 番号・文書 | 内容 | 前提となる番号 |
| --- | --- | --- |
| [CORE-0006](adr/core/CORE-0006-typed-pipeline-contracts.md) | 型付きStage・graph・値と要求 | なし（固定基準の既存判断のみ） |
| [CORE-0007](adr/core/CORE-0007-compiled-pipeline-plan.md) | 一般のCompiledPipelinePlan | Core 5 |
| [CORE-0008](adr/core/CORE-0008-pipeline-templates.md) | 一般のtemplate構築とCPU評価 | Core 5、6 |
| [CORE-0009](adr/core/CORE-0009-immediate-pipeline-planning.md) | 一般の即時構築とCPU評価 | Core 5、6、7 |
| [GRAPHICS-0059](adr/graphics/GRAPHICS-0059-graphics-boundary-contracts.md) | 相互参照するGraphics公開境界 | Core 5〜8 |
| [GRAPHICS-0060](adr/graphics/GRAPHICS-0060-compiled-plan-result.md) | Graphics frameコンパイル結果 | Core 5〜8、59 |
| [GRAPHICS-0061](adr/graphics/GRAPHICS-0061-immediate-planning.md) | 即時宣言 | Core 5〜8、59、60 |
| [GRAPHICS-0062](adr/graphics/GRAPHICS-0062-template-planning.md) | テンプレート宣言 | Core 5〜8、59、60 |
| [GRAPHICS-0063](adr/graphics/GRAPHICS-0063-image-effect-lowering.md) | 画像効果の解析とLower | Core 5〜8、59、62 |
| [GRAPHICS-0064](adr/graphics/GRAPHICS-0064-common-gpu-planning.md) | 共通GPU計画とbinding | Core 5〜8、59、62 |
| [GRAPHICS-0065](adr/graphics/GRAPHICS-0065-frame-execution-lifetime.md) | frame実行と寿命 | Core 5〜8、59、60、62、63、64 |
| [GRAPHICS-0066](adr/graphics/GRAPHICS-0066-submission-interop.md) | 共同送信とinterop | Core 5〜8、59、60、64、65 |
| [GRAPHICS-0067](adr/graphics/GRAPHICS-0067-rendergraph-pipeline-lowering.md) | RenderGraph変換 | Core 5〜8、59、60、62、63、64、65、66 |
| [GRAPHICS-0068](adr/graphics/GRAPHICS-0068-drawing2d-pipeline-lowering.md) | 2D入力変換 | Core 5〜8、59、60、62、63、64、65、66、67 |
| [GRAPHICS-0069](adr/graphics/GRAPHICS-0069-graphics-host-loop.md) | 表示host loop | Core 5〜8、59、60、62、63、64、65、66、67、68 |
| [GRAPHICS-0070](adr/graphics/GRAPHICS-0070-unified-graphics-execution.md) | 統合判断と高度な混在例 | Core 5〜8、59、60、61、62、63、64、65、66、67、68、69 |

同じ変更のADR本文から別の新規ADRへリンクせず、現在の構成の案内はここに集める。削除行・変更前コード・固定SHAのソース説明は基準実装の履歴であり、新しい公開型の前提とは区別する。公開型はnamespace・名前・generic arityごとに一つの正規所有者だけを持つ。

## 整理前からの対応

番号は再利用せず、新しい範囲へ整理した。mainに取り込まれた既存ADRの識別子・日付・本文は変更しない。

| 整理前 | 現在の判断・契約 |
| --- | --- |
| 46 | 70 |
| 47 | 67 |
| 48 | 68 |
| 49 | Core 5（Graphics固有の条件は59、2DのBuild予算は68） |
| 50 | 64（公開宣言は59） |
| 51 | 63 |
| 52 | 65（公開宣言は59）。上位frontendを使う統合例は70 |
| 53 | 66（公開宣言は59）。上位frontendを使う統合例は70 |
| 54 | 69 |
| 55 | 60（公開宣言は59）。上位frontendを使う統合例は70 |
| 56 | 61。上位frontendを使う統合例は70 |
| 57 | 62（公開宣言は59）。上位frontendを使う統合例は70 |

## 正規所有と利用上の境界

- Core 5: Stage/Factory/Processor、1〜6入力visitor、IPipelineTemplate基盤契約、低水準definition/edge、有限予算、一般lease・schema・要求・CPUとopaque値の契約。
- Core 6: PipelineBuilderとPort、Compile、検証済PipelineProgram、CompiledPipelinePlan、Core発行PipelineRunContext/NodeInvocation、typed node identityと共通二段階実行。
- Core 7: 専用PipelineTemplateBuilder.BuildとPipelineTemplate。Core 8: 入力依存の即時構築。通常builder.Compileで共通実行結果へ合流する。
- 59: GraphicsのISchema・SchemaExtent・Host/Device・発行とimport、共通builder、context capabilities/factory、資源とPlanValue、session由来の派生builderと非所有宣言view、内部compiled state、共通plan/run、事前解析済template、export、interop lease/version、batch/ticket/receiptとnative追加契約。相互参照型の宣言だけを集約し、機能の算法は集約しない。
- 63: ImageEffectsのAnalyze/Lowerとarityを持つ公開契約。削除したAppendPassesは基準実装の履歴。
- 67: RenderGraph frontendの公開契約。
- 68: Drawing2DとDrawing2D.RenderGraphの公開契約。
- 69・70: 消費者の統合例であり、別の正規公開型を宣言しない。

一般bundleの64子制限と専用directory全走査、旧versionと外部reader、whole-table物理露出、recipe freeze、複数epoch、frame one-shot、独立export/use、受理不明隔離、surface pin、回収再試行を維持する。CPUのnew PipelineBuilderとGPUのsession.CreateBuilderに続くCompileはいずれも公開abstract CompiledPipelinePlanを返す。CPUとGPUの実装はinternal派生で、PrepareとExecuteのreceiverは同じ共通planである。GPUの計画・barrier・native Submit/Wait・epoch・退役を派生のoverrideで内部解決する。Declareは任意の全frame authoring extensionで、独立Core結果から別公開GPU結果への変換ではない。CPU planはReusable、bound GPU planはSingleUseを明示する。削除した未統合Graphics 58の番号は再利用しない。

CPUはnew PipelineBuilder(budget, inputDescription)→Input/Then/Stage/Invoke→Compile(output)、GPUはsession.CreateBuilder(budget, inputDescription)→同じtyped宣言または非所有Plan view→Compileで共通結果を作る。成功時はcapture・予約・IRをcompiled stateへ一回移管し、builder.Dispose後もplanとexport予約は有効である。Core 5はStage・値・予算・専用IPipelineTemplateと解析記述・低水準definitionとvisitor・edge、Core 6が相互参照するbuilder/Portと結果、Core 7/8が構築形式、Graphics 59以降が派生とnative境界を定める。

専用構築はnew PipelineTemplateBuilder→Build(output)→PipelineTemplateであり、CPU/GPU builder.Invoke(template, typedRoot)から共通Compileへ進む。BuildがDAG・Describe・slot mapを一度固定し、挿入ではfresh identityと境界上限を検証する。全体資源最適化は最終Compileへ残す。成功Invokeはmetadataをpinし、template.Dispose後も既存consumerは有効である。

InvokeとDeclareは同じatomic pinと挿入transactionを使い、途中失敗は追加分だけrollbackする。rollback不能ならFailedSealedで追記とCompile/Buildを拒否する。template自己参照はDispose/RetireAsyncで一回返し、最後の所有artifact返却失敗はtemplate/program/builder/planの到達可能台帳と各公開RetireAsyncへ残す。Core Buildの一般検証と、Declare/最終Graphics Compileのbackend適合検査を分離する。
