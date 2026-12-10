# Lumyte.UI.Application.Desktop

UseDesktopでWindows STAまたはLinux X11のownerとwgpu提示を起動します。TSFはWindowsのみです。実GPUやOSの対応確認と、managed fixtureの検証は区別します。

Windowsでは`LUMYTE_UI_GRAPHICS_BACKEND=Direct3D12`で既存のDirect3D12 HWND surfaceを使って提示できます。既定値は`Wgpu`です。未対応の指定は起動時にエラーになります。
