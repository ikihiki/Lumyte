# GPU 描画の流れ

[2D の図形](drawing2d/shapes.md)を描きたいだけなら、最初からシェーダーを書く必要はありません。自分で描画を組み立てるとき、あるいは画面が出ないときは、次の順に境界を確認します。

## 1. 使える機能を調べる

[ブラウザーの WebGPU](browser.md)、[Vulkan と wgpu](native.md)、[Direct3D 12 と WARP](direct3d12.md) から実行先を一つ選びます。デバイスが作れることと、必要なテクスチャ形式・サイズに対応することは別です。まず対応機能と上限を確認します。

## 2. データと描き方を分ける

三角形を描くなら、頂点の位置や色はバッファに、画像はテクスチャに置きます。頂点をどこに置き、各画素にどの色を書くかを決めるのがシェーダーです。

- [バッファとテクスチャ](../../../src/Graphics/Lumyte.Graphics.Abstractions/README.md)：サイズ、用途、ビューと所有者を決めます。
- [シェーダーのコンパイル](../../../src/Graphics/Lumyte.Graphics.Shaders/README.md)：プログラムと描画状態を組み合わせてパイプラインを作ります。
- [引数の転送](../../development/shader-data.md)：C# 側のレイアウトとシェーダー側の読み取りが一致することを確認します。

## 3. 記録・送信・完了を分ける

描画命令を記録しただけでは GPU は処理しません。コマンドを送信し、画面に出す場合は表示用の画像を提示します。送信直後にバッファを破棄せず、最後の使用が完了してから解放します。異常があれば[検証用デバイス](../../../src/Graphics/Lumyte.Graphics.Validation/README.md)で寿命や同期を調べます。

## 4. 複数の処理をつなぐ

場面を描く → ぼかす → UI を重ねる、という 3 パスでは、中間画像を後続の処理が読むまで残します。[RenderGraph のコピー例](../../../src/Graphics/Lumyte.Graphics.RenderGraph/README.md)では、各パスの読み書きを宣言し、残したい出力を指定してからコンパイルします。出力を残すことと、CPU が読み取れる状態にすることは別です。

[CPU の処理計画](../pipelines/README.md) ／ [デバイスロストからの復旧](../../../src/Graphics/Lumyte.Graphics.Hosting/README.md) ／ [共通契約の検証コード](contracts.md)
