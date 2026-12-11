# ドキュメントのBrowser host

Markdownから生成したDrawingExampleCatalogのfactoryを、1つのiframeにつき1例だけ起動する。
C#が入力・状態・Canvas2D記録を処理し、既存Lumyte BrowserDeviceとRenderer2DでWebGPUへ送る。
既存のGPUCanvasContext surface／swapchainへGPU描画パスで提示する。
Renderer2DのsRGB中間ターゲットはGPU上に保持し、提示shaderで一度だけ色変換する。
CPU readback・ImageData・Canvas2Dは使用しない。
JavaScriptで図形を再構築せず、WebGPUが使えなければ明示的に失敗する。

```sh
dotnet run --project tools/docs/Lumyte.Documentation.Site -c Release -- --publish-browser
```

InputAsyncの呼び出しはJavaScriptのqueueで直列化し、モデル変更・resize・GPU資源の再利用を重ねない。
Stopはqueue完了後にrenderer・target・swapchain・surface・present shader・deviceを破棄する。リセットは同じfactoryから状態を新規作成する。
pagehideはbest-effort cleanupであり、ブラウザーのページ破棄を非同期GPU待機で阻止できるとは扱わない。
親ページからの明示的な再起動は、origin・source・request IDを照合した停止応答を待ってからiframeを除去する。

現在は320×180の論理領域をDPRと表示幅へ合わせる。pointermoveはrequestAnimationFrameでまとめる。
C#側の期待結果はBrowserでは実行せず、xUnitの生成RunAsyncでだけ実行する。
Canvas imageは描画準備のawaitを終えてから取得し、同じ描画ターンでsubmit／presentする。
中間ターゲットを含むGPU-only提示であり、単一パス・zero-copy・性能の保証は含めない。
