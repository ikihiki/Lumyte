# モジュール別差分ビルドの移行案

[ADR-0005](../adr/0005-slnx-module-aware-build.md)を実装へ接続するための作業分割である。この文書とADRは設計提案であり、記載した新targetはまだ利用できない。

## 変更しないもの

既存のFallout、MSBuild、Cargo、Slangを維持する。製品のアセンブリ名とパッケージ名は、配置変更だけを理由に変更しない。既存ADRの本文・識別子・配置も保持する。

## 作業の順序

1. **入力と参照の棚卸し**: プロジェクト、構成、共有入力、既存の検証を列挙する。所属不明と未宣言入力を解消するまで対象を省略しない。
2. **定義の読込と境界検査**: 独立した機能からモジュール`.slnx`を導入する。移行中は現在のパスを明示登録し、全体ビューと所属定義を区別する。標準ツールのProperties往復保存を先に検証する。
3. **計画だけの比較**: C#のPlanAffectedを追加し、現在の全体CIと並べて対象の理由を確認する。この段階では製品ビルドを減らさない。
4. **必要依存を含む選択ビルド**: Signalsなどの機能でBuildMissingを使う。出力と必要な検証を全体実行と比較する。
5. **成果物再利用**: 構成別の成果物と参照解決を実装する。RequirePrebuiltで未変更依存のコンパイルを禁止し、MSBuildとnativeの実行ログを照合する。
6. **特殊工程への接続**: Browser、AOT、native、シェーダー、実行文書の入力とpublishを接続する。CPU成功を他の環境の成功として扱わない。
7. **配置の移行**: モジュールごとに製品、テスト、サンプル、文書を移す。ProjectReference、import、サイト取り込み、配布資産、再コンパイル禁止の対象パスを更新する。
8. **CIの対象選択を切替**: C#の計画からワーカーへ工程を割り当てる。全体実行と比較できる入口は維持する。

## C#コードの責務

初期配置は既存の`build/_build.csproj`内にまとめる。

```text
build/
  Build.Affected.cs             # Falloutのtargetと引数
  Planning/
    ModuleSolutionReader.cs     # slnxの所属と公開情報
    GitChangeReader.cs          # base/headと作業ツリー差分
    MSBuildGraphReader.cs       # 構成ごとの参照と入力
    InputOwnershipResolver.cs   # 入力と利用者の対応
    BoundaryValidator.cs        # 公開境界と例外
    ImpactAnalyzer.cs           # 旧・新グラフでの影響伝播
    BuildPlanner.cs             # 理由付きの工程選択
  Execution/
    PlanExecutor.cs             # 入力再検査、依存順、排他、キャンセル
    MSBuildWorker.cs
    NativeWorker.cs
    TestWorker.cs
    DocumentationWorker.cs
  Artifacts/
    ArtifactKeyBuilder.cs
    ArtifactStore.cs
    ArtifactMaterializer.cs
```

Git、MSBuild評価、キャッシュの読込、プロセス起動を分離し、固定した入力情報で計画ロジックをテストする。ビルドrunner自体は計画の実行前に準備し、製品コンパイルの禁止と区別する。

## 検証の分割

計画ロジックには、ファイルの追加・削除・移動、参照の削除、条件付き参照、共有入力、設定変更を含むfixtureを用意する。対象の集合だけでなく選択理由も照合する。

MSBuild連携は実際の小さなプロジェクト群で検証する。未変更依存を復元しても参照アセンブリや実行時資産が解決できること、許可していないコンパイルが失敗することを確認する。

実環境では既存の全体検証と比較する。共有Runnerが原因で対象範囲が広い場合はそのまま報告し、未分離の部分を差分計画から隠さない。

## 完了の判定

各工程は計画、成果物キー、実行ログを残す。設計の採用、選択ビルドの実装、成果物再利用、全環境の検証完了を別々に管理する。文書PRの取り込みだけで従来の全体CIを無効にしない。
