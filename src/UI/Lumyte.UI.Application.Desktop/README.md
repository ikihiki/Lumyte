# Lumyte.UI.Application.Desktop

`UseDesktop` は Windows STA または Linux X11 のウィンドウを管理します。TSF は Windows のみです。

起動前に `LUMYTE_UI_GRAPHICS_BACKEND` を指定すると同じ UI の描画先を変更できます。値の大文字と小文字は区別されます。

| 設定値 | Windows | Linux X11 |
| --- | --- | --- |
| `Wgpu`（既定） | HWND | Xlib |
| `Vulkan` | Win32 surface | Xlib surface |
| `Direct3D12` | HWND | 非対応 |

Vulkan では [Vulkan 1.3 と画面提示に必要な拡張](../../Graphics/Lumyte.Graphics.Vulkan/README.md#画面提示とフレームの同期) が必要です。明示したバックエンドが使えない場合は初期化エラーを返します。Wgpu のネイティブ実装が内部で選ぶ API は環境に依存します。

画面の形式と提示モードは、同じサイズで設定が有効な間は再利用します。ウィンドウのサイズ変更、画面の再作成、取得または提示での `Suboptimal` や `Outdated` の通知を受けたときに再選択します。
