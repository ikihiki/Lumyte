# ドキュメントのBrowser host

Markdownから生成したDrawingExampleCatalogのfactoryを、1つのiframeにつき1例だけ起動する。
C#が入力・状態・Canvas2D記録を処理し、既存Lumyte BrowserDeviceとRenderer2DでWebGPUへ送る。
GPU完了とreadbackを待ったsRGB画素だけをJavaScriptへ渡し、ImageDataで提示する。
JavaScriptで図形を再構築せず、WebGPUが使えなければ明示的に失敗する。

```sh
dotnet run --project tools/docs/Lumyte.Documentation.Site -c Release -- --publish-browser
```

InputAsyncの呼び出しはJavaScriptのqueueで直列化し、モデル変更・resize・GPU資源の再利用を重ねない。
Stopはqueue完了後にrenderer・target・deviceを破棄する。リセットは同じfactoryから状態を新規作成する。
pagehideはbest-effort cleanupであり、ブラウザーのページ破棄を非同期GPU待機で阻止できるとは扱わない。
親ページからの明示的な再起動は、origin・source・request IDを照合した停止応答を待ってからiframeを除去する。

現在は320×180の論理領域をDPRと表示幅へ合わせる。pointermoveはrequestAnimationFrameでまとめる。
C#側の期待結果はBrowserでは実行せず、xUnitの生成RunAsyncでだけ実行する。
このreadback提示は最小の文書hostで、GPU surfaceへのzero-copy提示や性能の保証は含めない。
