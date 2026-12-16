# UI：状態とイベント

ユーザーの操作に応じて画面の表示を更新します。

<!-- docs:from-component button -->

## 数値と表示を共有する

音量を表す数字とつまみを別々の変数にすると、どちらかだけ変更したときにずれます。
[音量を変える](../numeric.md#example-volume)例では一つの Signal を両方から読みます。

## 読む場所と書く場所

1. 画面を組み立てる前に `var volume = Signal.Create(65d);` を一度実行します。
2. 数値表示と Slider の `value` に `volume.Value` を使います。
3. `onChanged: next => volume.Value = next` で通知された値をそのまま保存します。

ボタンの `onClick` は操作だけを通知するので、自分で次の値を決めます。
スイッチの `onChanged` は次の値を渡すので、さらに反転しません。

## 共有するか、分けるか

- [二つの音量](../tutorial/reuse.md)：同じ関数に別々の Signal を渡し、片方だけを変えます。
- [確認画面](../tutorial/navigation.md)：画面の切り替えより外に状態を置き、戻ったときに引き継ぎます。
- [関数コンポーネント](../functions.md)：部品内だけで保持したい値には `UseSignal` を使います。

合計のように元の値から決められる状態は、別の書き込み可能な値にせず、[導出値](../../signals/README.md)にします。
再読み込みを越えて残す場合はアプリ側の保存先が必要です。

次は[入力部品と状態をつなぐ](../controls.md)か、[配置と入力範囲](layout.md)に進みます。
