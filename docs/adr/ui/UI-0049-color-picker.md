# ADR-UI-0049: RGBAの編集状態をまとめるColorPicker

- 状態: 採用
- 日付: 2026-12-19
- 基準コミット: `971647a7c3a0d1287b9c0831bf36a714c4f51583`

## 背景

画面の作成者は色と透明度を選ぶ入力欄を必要とする。基準時点ではSliderを並べられるが、成分ごとの更新、色の組み立て、プレビュー、通知を利用側で結び付ける必要がある。

根拠は基準コミットの [`Compose.Slider.cs`](https://github.com/ikihiki/Lumyte/blob/971647a7c3a0d1287b9c0831bf36a714c4f51583/src/UI/Lumyte.UI.Controls/Compose.Slider.cs) の `Slider.Value`、`OnChanged`、`OnCommitted` である。

## 決定

ColorPickerはRGBAの採用済み値を一つの実行時要素で保持する。成分編集には既存Sliderを使い、透明度を市松模様のプレビューで示す。利用者は成分別の通知ではなく、一つの色の変更と操作完了を受け取る。

### 利用者の変更前・変更後

変更前は利用側が成分を組み立てる。以下は赤成分だけを編集する最小の代替例で、ホスト構築は省略する。

```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Controls.Compose;

static Widget Before(SRgba<float> color, System.Action<SRgba<float>> changed)
{
    return Slider(value: color.R, min: 0, max: 1,
        onChanged: red => changed(new SRgba<float>((float)red, color.G, color.B, color.A)));
}
```

変更後のAPIでは全成分とプレビューをまとめて宣言する。以下もホスト構築を省略した宣言例である。

```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Controls.Compose;

static Widget After(SRgba<float> color, System.Action<SRgba<float>> changed)
{
    return ColorPicker(value: color, onChanged: changed, width: 240, height: 144);
}
```

### 値と通知の契約

色は直線アルファのsRGBとし、各成分は0〜1の有限値とする。値とStepは宣言準備時に検査し、不正値を採用せず例外にする。Stepは0より大きく1以下とし、ユーザー操作だけをSliderの格子へ丸める。

以下は半透明色を渡し、アルファの編集行だけを隠す例である。

```csharp
ColorPicker(value: new SRgba<float>(0.2f, 0.5f, 0.8f, 0.25f), showAlpha: false);
```

RGBを編集してもアルファの0.25を保持する。HSV、スポイト、16進文字列入力をこの部品の契約には加えない。

採用済み値は実行時要素に保持し、宣言を共有する画面間では共有しない。同じ宣言の再準備は編集状態を保持し、新しい宣言の値は通知せず採用する。変更通知の後に破棄や宣言置換が起きた場合、古い子からの完了通知を破棄する。

以下では操作途中の変更と完了を別々に受け取る。

```csharp
ColorPicker(onChanged: color => Preview(color), onCommitted: color => Save(color));
```

`Preview` と `Save` は利用側の処理である。OnChangedは色が変わった後、OnCommittedは各行の完了時に呼び、値が変わらない完了も通知する。

### 外観と入力の契約

行の外観は継承テーマとSliderStyleで解決する。専用のテーマ識別子を増やさず、既存Sliderのキーボード、キャプチャ、無効状態を利用する。

以下は全成分に同じつまみ色を指定する例である。

```csharp
ColorPicker(channelStyle: new Lumyte.UI.Controls.SliderStyle
{
    ThumbColor = new SRgba<float>(0.2f, 0.4f, 0.8f, 1),
});
```

子の操作は通常のSliderとして自動化に公開する。親はグループを表し、各行の名前はRed、Green、Blue、Alphaとする。

### API差分

次の公開宣言を追加する。既存部品の宣言は変更しない。

```diff
 namespace Lumyte.UI.Controls
 {
+    public static partial class Compose
+    {
+        public static partial class Definitions
+        {
+            public partial class ColorPicker : Widget
+            {
+                // 0〜1の有限成分。直線アルファのsRGB。既定は不透明な黒。
+                public SRgba<float> Value { get; set; }
+                // 既定はtrue。falseでも受け取ったアルファを保持する。
+                public bool ShowAlpha { get; set; }
+                // 0より大きく1以下。既定は1.0 / 255。
+                public double Step { get; set; }
+                // nullなら各Sliderの継承テーマを使う。
+                public SliderStyle? ChannelStyle { get; set; }
+                public Action<SRgba<float>>? OnChanged { get; set; }
+                public Action<SRgba<float>>? OnCommitted { get; set; }
+            }
+        }
+    }
+    public sealed class ColorPickerElement : UiElement<Compose.Definitions.ColorPicker>
+    {
+        // 採用済み値を返す。宣言を書き換えない。
+        public SRgba<float> Value { get; }
+    }
 }
```

## 検討した代替案

- **利用側で毎回組み合わせる案**: 独自画面には適するが、色と成分の対応、採用状態、通知の扱いが重複する。標準のRGBA入力を部品としてまとめる。
- **HSV平面と独自ポインター処理を持つ案**: 色相から選ぶ操作に適するが、色空間変換と入力所有を新たに持つ。既存Sliderを用いるRGBA編集に範囲を絞る。

## 結果と影響

利用側は色の受け渡しと保存の判断を担い、成分の組み立てとプレビューの状態管理を部品へ任せられる。直線アルファの色を渡す責務は利用側に残る。独自色空間やOSダイアログは別の処理で扱う。

受け入れ条件は成分の独立編集、透明度保持、画面ごとの状態独立、不正値拒否、外部更新の通知抑止、再入時の古い通知抑止とする。表示と入力の接続は実際の子Sliderを通して検証する。
