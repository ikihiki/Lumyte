# SplitView

有限の領域を複数のペインへ配分し、分割線をドラッグまたはキーボードで移動する。ペインは通常の子であり、`SplitView.Pane` は余分なWidgetを追加せず親データを付与する。

## Playground

分割線をドラッグして配分を変更できます。Controlsでは方向と分割線の寸法を比較できます。

## 矩形のペインを配置する

以下は宣言を返す関数である。呼び出し側は有限の幅と高さを持つ親へ配置する。たとえばUiSurfaceのルートなら、`SetViewport(new(640, 360))` の後に `UpdateLayout()` する。描画ホストと入力ルーティングの接続は省略する。

```csharp
using System;
using System.Collections.Generic;
using Lumyte.UI;
using Lumyte.Mathematics.Colors;
using static Lumyte.UI.Compose;
using Widget = Lumyte.UI.Widget;

static Widget CreatePanes(Action<IReadOnlyList<float>> saveSizes)
{
    return SplitView(onCommitted: saveSizes)[
        Rectangle(key: "navigation", fill: new SRgba<float>(0.15f, 0.2f, 0.3f, 1),
            with: [SplitView.Pane(weight: 1, minimum: 80, maximum: 300)]),
        Rectangle(key: "document", fill: new SRgba<float>(0.9f, 0.9f, 0.95f, 1),
            with: [SplitView.Pane(weight: 2, minimum: 120)])];
}
```

`saveSizes` は完了時点の表示ペインの主軸サイズを宣言順に受け取る。値はピクセル単位の読み取り専用コピーであり、宣言のweightそのものではない。

## 主な引数と既定値

- `orientation`: `UiOrientation.Horizontal`。左右に並べる。`Vertical` なら上下に並べる。
- `dividerThickness`: `4`。見える分割線の幅。有限かつ非負とする。
- `minimumHitSize`: `8`。分割線の入力領域。正の有限値で、`dividerThickness` 以上とする。
- `smallStep`: `8`、`largeStep`: `40`。キーボードの移動量。いずれも正の有限値とする。
- `dividerColor`: `SRgba<float>(0.35f, 0.4f, 0.5f, 1)`。
- `onChanged` と `onCommitted`: `null`。後述の変更通知と完了通知を受け取る。
- `SplitView.Pane` の `weight`: `1`、`minimum`: `0`、`maximum`: `float.MaxValue`。weightは正の有限値、minimumは非負の有限値、maximumはminimum以上の有限値とする。

不正な数値は `ArgumentOutOfRangeException` となる。主軸だけでなく両軸が有限でなければ、レイアウト時に `InvalidOperationException` となる。安定した子の識別には `key` を使う。非nullのキーは空でなく、兄弟間で重複しないことが必要である。

## 配分と境界

分割線の領域を除き、minimumを確保して残りをweightで配分する。領域不足ではminimumを比例縮小する。maximumによる切り詰め後の余剰は他のペインへ再配分せず、末尾の空白として残す。

たとえば幅 `104`、分割線 `4`、二つのminimumが各 `80` なら、各ペインは `50` となる。幅 `204`、minimumが `0`、weightが各 `1`、maximumが各 `60` なら各 `60` となり、残り `80` は空白になる。`maximum: float.PositiveInfinity` や `weight: 0` は許容しない。

## ポインターとキー操作

分割線で押すとポインターをキャプチャし、入力領域の外でもドラッグを継続する。移動は隣接する二つのペインの合計サイズを保ち、両者のmin/maxで制限する。離すと操作を完了する。

Tabで分割線へフォーカスを移し、横配置では左右、縦配置では上下の矢印キーを使う。ShiftまたはControl付きではlargeStep、修飾なしではsmallStepで移動する。HomeとEndは許容範囲の先頭と末尾へ移動する。キーを離すと完了し、押し続けた反復は同じ操作として扱う。AltまたはMeta付きの移動は処理しない。

Escape、ポインターのCancel、フォーカス喪失は操作を取り消す。子の構成・順序・表示状態・有効状態や軸方向が変わった場合も継続中の操作を取り消す。取消は既に採用したサイズを巻き戻す操作ではない。

## 状態とコールバック

`onChanged` は入力によるサイズ変更がレイアウトに採用された後に通知する。同じ値へのクランプでは変更通知を発行しない。`onCommitted` はポインターを離す、またはキャプチャ中のキーを離す正常終了の後に通知する。取消では発行しない。初期配置や親のリサイズだけではこれらの操作通知を発行しない。

同じペイン要素とweightを保つ再構築では操作後の配分を維持する。weightの変更は宣言値による再配分を要求する。更新準備が失敗した場合は公開済みのサイズと入力状態を維持し、未採用の結果を通知しない。

Automationの分割線は数値設定アクションを持つ。値は隣接ペイン合計に対する前側の割合 `0..1` であり、キー操作の完了通知とは異なる。OSのアクセシビリティブリッジや読み上げ対応は保証しない。

## テーマ・スタイルのリファレンス

この部品自身に登録できる専用Styleプロパティはありません。

| 項目 | 対応・適用先 |
| --- | --- |
| テーマ経由の設定 | 本体専用のThemeKeyなし。 |
| 継承と適用範囲 | 同一Surface内の子が参照するTheme／Styleを継承します。 |
| 個別指定・制限 | 分割線の色と寸法はdividerColor、dividerThickness、minimumHitSizeで直接指定します。ペインの子が参照するThemeと文字設定は継承されます。 |

[テーマとStyleの解決順序](../styling/theme.md) ／ [文字設定の詳細](../styling/typography.md)
