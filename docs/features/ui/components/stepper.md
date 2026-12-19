# 手順と進捗を示す（Stepper）

順序付きの手順を表示し、現在位置の変更を通知する。各手順が業務上完了したかどうかの検証は利用側で行う。

## Playground

見本を実行し、通常のButton入力で位置の切り替えを試せる。

## 使用例

入力と描画を行うUIホストの構築は省略する。Textには継承する `UiTextContext` の文字サービスを供給する。

```csharp
using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

static Widget Build(NavigationItem[] steps, int current, System.Action<int> changed)
{
    return Stepper(items: steps, stepIndex: current, onStepChanged: changed,
        stepTemplate: step => Text(value: (step.IsCompleted ? "完了 " : step.IsCurrent ? "現在 " : "") + step.Item.Label),
        width: 288, height: 28);
}
```

## プロパティと通知

- `Items` はコピーする。最大128項目で、非空のキーとラベルを持ち、キーはordinal比較で一意とする。
- `StepIndex` は0始まりの宣言値で、負数を拒否し、採用時に範囲へ丸める。空なら実行時の `StepIndex` は-1となる。
- `StepTemplate` は必須で、`StepContext` の `Item`、`Index`、`IsCurrent`、`IsCompleted` を受け取る。現在位置より前の項目を `IsCompleted` として提示する。
- `AllowFutureNavigation` の既定値はtrueである。falseなら現在より後ろへのユーザー移動を禁止する。
- `IsReadOnly` は全移動を禁止する。`OnStepChanged` はユーザーによる位置変更後に呼ぶ。

## 操作と制約

項目は通常のButtonで操作する。外部からの宣言変更は通知せず採用する。`IsCompleted` は順序上の表示情報であり、作業結果を保存する完了履歴ではない。検証を伴う手続きでは、先への移動を禁止し、利用側で検証して次の宣言を渡す。

宣言と外部リストは利用中に並行変更しない。同じ宣言の再準備では採用済み状態を保持し、新しい宣言では初期値を通知せず採用する。古い宣言のコールバックは破棄する。

## 関連

- [部品カタログ](../components.md)
- [レシピ集](../recipes.md)

## ソース

- `src/UI/Lumyte.UI.Controls/Compose.Stepper.cs`

## テーマ・スタイルのリファレンス

専用のStyleとThemeKeyを追加せず、子の既存部品の継承テーマを使う。

| 役割・適用先 | 外観の型 | 未指定時の標準解決値 |
| --- | --- | --- |
| ボタン | `ButtonStyle` | 継承テーマの標準Button |
