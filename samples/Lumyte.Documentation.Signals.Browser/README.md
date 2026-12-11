# SignalsのBrowser host

Signals.Examplesの生成catalogを直接呼ぶ、WebGPU非依存のWasmアプリ。
JavaScriptは操作ボタンと値・ログをDOMへ表示するだけで、状態・Computed・Effect・Batchの挙動はC#に置く。
例はiframe単位で独立する。カード上部の再起動は購読のDisposeを確認してから新しいiframeへ置き換える。
テーマ変更と停止要求は、親windowのsource・originを検証して受け付ける。

```sh
dotnet publish samples/Lumyte.Documentation.Signals.Browser -c Release
```

Wasm workloadは必要だが、Slangや描画backendは不要。
