# ADR-UI-0048: キャプチャ付き分割操作と制約付きペイン配分

- 状態: 採用
- 日付: 2026-12-18
- 基準コミット: `9ff9b9c4320381f314ef2a17f49d57aaf1abdc4f`

## 背景

編集画面の作成者はナビゲーションと本文を横に並べた後、利用者が幅を変更できるようにしたい。基準時点のFlexは軸方向の配置を提供するが、分割線の入力所有、隣接ペインの制約、操作完了通知はアプリケーション側で実装する必要がある。

根拠は基準コミットの [`Compose.Flex.cs`](https://github.com/ikihiki/Lumyte/blob/9ff9b9c4320381f314ef2a17f49d57aaf1abdc4f/src/UI/Lumyte.UI/Compose.Flex.cs) の `Flex.Orientation` と `Flex.Spacing`、[`FlexElement.cs`](https://github.com/ikihiki/Lumyte/blob/9ff9b9c4320381f314ef2a17f49d57aaf1abdc4f/src/UI/Lumyte.UI/FlexElement.cs) のレイアウト処理である。

## 決定

SplitViewの実行時要素がペイン配分と分割線の入力を所有する。宣言は初期weightとmin/max、通知コールバックを渡し、操作途中の配分は通常のレイアウト準備を経て採用する。

### 利用者の変更前・変更後

変更前のFlexでは二つの矩形を指定した幅で並べられる。次の宣言には分割線の操作がなく、幅の変更には別の入力処理と再構築が必要になる。

```csharp
using Lumyte.UI;
using Lumyte.Mathematics.Colors;
using static Lumyte.UI.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

static Widget CreatePanes()
{
    return Flex(orientation: UiOrientation.Horizontal, spacing: 4)[
        Rectangle(width: 200, height: 360,
            fill: new SRgba<float>(0.15f, 0.2f, 0.3f, 1)),
        Rectangle(width: 436, height: 360,
            fill: new SRgba<float>(0.9f, 0.9f, 0.95f, 1))];
}
```

変更後の提案APIではペインを通常の子として渡す。以下は宣言だけを返す関数であり、描画と入力ホストの初期化は省略する。呼び出し側は両軸の有限領域を与える。

```csharp
using System;
using System.Collections.Generic;
using Lumyte.UI;
using Lumyte.Mathematics.Colors;
using static Lumyte.UI.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

static Widget CreatePanes(Action<IReadOnlyList<float>> saveSizes)
{
    return SplitView(onCommitted: saveSizes)[
        Rectangle(key: "navigation", fill: new SRgba<float>(0.15f, 0.2f, 0.3f, 1),
            with: [SplitView.Pane(weight: 1, minimum: 80, maximum: 300)]),
        Rectangle(key: "document", fill: new SRgba<float>(0.9f, 0.9f, 0.95f, 1),
            with: [SplitView.Pane(weight: 2, minimum: 120)])];
}
```

`saveSizes` は操作完了後のサイズを受け取る。Paneは親データであり、矩形とSplitViewの間に配置用Widgetを挟まない。

### 有限領域と制約の境界

両軸の有限制約を要求し、無限の領域ではレイアウトを `InvalidOperationException` で拒否する。minimumを確保した残りをweightで配分し、領域不足ではminimumを比例縮小する。maximumで切り詰めた余剰は再配分せず空白として残す。

たとえば主軸長104、分割線4、minimumが各80なら、二つのペインは各50になる。主軸長204、weightが各1、minimumが0、maximumが各60なら各60となり、残り80は空白になる。小さい親へ収めるためminimumを絶対下限とはしない一方、maximumは上限として扱う。

`SplitView.Pane(weight: 0)` や `SplitView.Pane(maximum: float.PositiveInfinity)` は親データの適用時に `ArgumentOutOfRangeException` となる。`minimum: 80, maximum: 60` も同様である。ドラッグでは隣接二つの合計を保持し、両者のmin/maxを満たす位置へクランプする。

### 入力所有と取消

分割線で押すとポインターをキャプチャし、領域外へ移動しても同じ分割線が入力を受ける。キャプチャを取得できなければ操作を開始しない。フォーカスした分割線では軸方向の矢印キーとHome/Endを受け、キーキャプチャにより反復とキー解放を一つの操作として扱う。

たとえば横配置で右矢印を押すと前側ペインをsmallStepだけ広げ、ShiftまたはControl付きならlargeStepで広げる。Home/Endは制約内の端へ移動する。AltまたはMeta付きの移動は処理しない。

Escape、ポインターCancel、フォーカス喪失は操作を取り消す。ペインの構成・順序・表示状態・有効状態、軸方向の変更でも継続中の入力所有を終了する。既に採用した配分は取り消さず、操作開始時点への巻き戻しは行わない。

### 採用と通知

入力によるサイズ変更が採用された後にOnChangedを呼ぶ。正常なポインター解放またはキャプチャ中のキー解放の後にOnCommittedを呼ぶ。たとえば上限で同じ位置へクランプした移動はOnChangedを発行しないが、正常終了はOnCommittedの対象になる。取消は完了通知しない。

通知には表示ペインの宣言順のサイズコピーを渡す。初期配置や親のリサイズだけでは操作通知を発行しない。OnChangedから再構築してペイン構成やサイズが変わった場合、古い構成のOnCommittedは発行しない。

同じ要素とweightを保つ再構築では操作後の配分を維持し、weightを変更すると宣言値から再配分する。更新準備が失敗した場合は旧配分を維持し、未採用の結果を通知しない。キーは非nullなら空でなく兄弟間で一意とし、並べ替え時の要素識別には安定したキーを使う。

### API 差分

主要な追加は以下のとおりである。数値は宣言の採用時に検査し、不正値はArgumentOutOfRangeExceptionとする。

```diff
 namespace Lumyte.UI.Compose.Definitions
 {
+    public partial class SplitView : Panel
+    {
+        // 既定値Horizontal。
+        public UiOrientation Orientation { get; set; }
+        // 既定値4。有限かつ非負。
+        public float DividerThickness { get; set; }
+        // 既定値8。正の有限値でDividerThickness以上。
+        public float MinimumHitSize { get; set; }
+        // 既定値8と40。正の有限値。
+        public float SmallStep { get; set; }
+        public float LargeStep { get; set; }
+        // 既定値(0.35, 0.4, 0.5, 1)。各成分は0..1。
+        public Lumyte.Mathematics.Colors.SRgba<float> DividerColor { get; set; }
+        // 既定値null。採用後と正常終了後の通知。
+        public Action<IReadOnlyList<float>>? OnChanged { get; set; }
+        public Action<IReadOnlyList<float>>? OnCommitted { get; set; }
+    }
 }
 namespace Lumyte.UI
 {
+    public static partial class UiParentDataFactories
+    {
+        // 既定値1、0、float.MaxValue。weightは正、minimumは非負。
+        // 全て有限でmaximum >= minimum。不正値は適用時に拒否する。
+        public static Action<Compose.Definitions.Widget> Pane(
+            this Compose.Definitions.SplitViewFactory factory,
+            UiArgument<float> weight = default,
+            UiArgument<float> minimum = default,
+            UiArgument<float> maximum = default);
+    }
+    public sealed class SplitViewElement
+    {
+        // 採用済み表示ペインサイズの読み取り専用コピー。
+        public IReadOnlyList<float> PaneSizes { get; }
+    }
 }
```

## 検討した代替案

Flexとアプリケーションの入力ハンドラーを組み合わせれば任意の配置を保てる。しかし各画面でキャプチャ、キー反復、隣接制約と取消を実装する必要があるため、共通の分割操作にはSplitViewを用いる。静的な配分だけが必要な画面ではFlexを引き続き使う。

移動ごとにコールバックで宣言weightを書き換える案は外部状態へ集約できる。一方、入力の所有中にも再構築を要求し、失敗した準備と完了通知の対応が利用側の責務になるため採用しない。実行時要素が採用済み配分を保持し、保存の契機をOnCommittedで渡す。

## 結果と影響

利用側は有限領域、安定したペイン識別と保存コールバックを用意する。最大値による空白と、狭い領域で最小値を下回る配分を許容する必要がある。既存Flexの動作は変更しない。

受け入れ条件は有限値検査、領域不足、最大値による切り詰め、キャプチャした領域外ドラッグ、キー反復と終了、構成変更時の取消、更新準備失敗後の配分保持とする。Automationの分割線は隣接ペイン内の割合0..1を設定できるが、OSブリッジや読み上げの保証は含まない。
