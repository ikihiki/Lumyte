# ADR-GRAPHICS-0076: Direct3D12のdescriptorを既存スロットへ直接更新する

- 状態: 採用
- 日付: 2026-12-06
- 基準コミット: `ed7873b8dee95f92af45c5b5816eea6010c02d9f`
- 変更関係: 具体化
- 関連判断: [GRAPHICS-0014の利用者が保証する条件](GRAPHICS-0014-caller-managed-resource-validation.md#利用者が保証する条件)

## 背景

[IArgumentTable](https://github.com/ikihiki/Lumyte/blob/ed7873b8dee95f92af45c5b5816eea6010c02d9f/src/Graphics/Lumyte.Graphics.Abstractions/IArgumentTable.cs)は論理登録を所有し、物理bindingの解決と利用者による同期を分離する。動的な描画で一つの登録を変えるたびに全descriptorを再構築すると、変更していない登録にも確保と書込みの費用が発生する。descriptorの寿命と更新先をtableに固定し、同期違反を防ぐための退避を通常経路へ追加しない方針を定める。

## 決定

Direct3D12ではdeviceのshader-visible heapをまとめて確保し、ArgumentTableがその中の固定blockを保持する。登録変更は同じ物理slotへ直接書き込み、使用状況に応じたcopy-on-write、別世代への退避、暗黙の完了待機を行わない。任意のmanaged検証層を選んだ場合は、上書きに関する誤用を警告として通知し、更新や提出を続ける。

### 利用者の変更前・変更後

同じtableを更新して次の描画へ渡す操作は変えない。実行結果に対する扱いを次のように定める。

| 操作 | 固定する前 | この判断で固定する動作 |
| --- | --- | --- |
| 一つの登録を変更 | 物理bindingの割当や再構築方法は実装に委ねる | 変更slotを直接更新し、既存blockを保持する |
| 過去のcommandが参照するslotを変更 | 過去の値が保存される保証はない | 過去の値を保存せず、結果をDirect3D12へ委ねる |
| 検証層を選んで同じ操作を行う | 同期の検出保証を共通APIは持たない | 保守的な上書き警告を出し、操作を続ける |

### descriptorの所有権と更新

tableごとのblockをdeviceのpage内に置き、初期化は最初のbinding生成時に一度だけ行う。同一resource・範囲・accessの再登録ではdescriptorを書き直さず、実際の変更は対象slotだけを書き直す。buffer内容の転送だけではdescriptorを更新しない。Releaseは対象slotをnull descriptorへ戻し、samplerは既定値へ戻す。bufferのread-only／read-write切替では対応するSRV／UAVを更新し、不要となった側をnullへ戻す。

記録済みcommandもblockの割当を保持するが、更新前のdescriptor内容は保持しない。tableとcommandの最後の参照がなくなった後にblockをpoolへ返す。commandはGPU完了後に破棄する。pageはdeviceの最大使用量まで保持して再利用し、shader ABIと既存の論理slot容量は拡張しない。

### 警告と利用者の責務

同期は利用者が管理する。raw Direct3D12 backendは競合を検出せず、GPUが参照しているdescriptorにも直接書き込む。結果が正しいこと、deviceやOSが動作を継続すること、managed例外として失敗することを保証しない。

managed検証層は、記録済み・実行中のcommandが保持するtableへの既存登録の書込みとReleaseを`System.Diagnostics.Trace.TraceWarning`で通知する。shaderの実際のアクセスslotを特定する方式ではなく、table単位で保守的に検出する。失効した登録参照を新たに使用する場合や提出時に再検証する場合も警告に留める。所属・範囲・破棄済みobject・barrierなど、別の不正を検査する例外は維持する。

以下は正常な更新順序を示す。table、buffer、記録・提出の生成と破棄は呼び出し側で管理する。

```csharp
await previousSubmission.WaitAsync();
previousCommands.Dispose();
var updated = table.WriteBuffer(0, nextBuffer.SliceElements(0, nextBuffer.Count));
// updatedを次の描画へ渡す。同じtableの物理slotを更新する。
```

完了前にWriteBufferを呼んでも退避や待機は行わない。検証層を選べば警告し、そのまま操作を続ける。古いGpuRefに保存されたresource・offset・countを新しい登録のmetadataへ修復する機能は提供しない。

### 公開APIと内部境界

公開signatureは追加・削除しない。対象は`Lumyte.Graphics.Abstractions.IArgumentTable`の`WriteTexture`、`WriteSampler`、二つの`WriteBuffer<T>`、`ReleaseTexture`、`ReleaseSampler`、`ReleaseBuffer`、`Dispose`と、それらを使う参照である。既存の`ValidationDevice(IGraphicDevice backend)`と`ValidationEnabled`の選択方法も変えない。警告の出力先は標準のTrace listenerで設定する。native debug layerとは独立している。

C#からnativeへの書込みはdevice、既存binding、slot、resourceのhandleと記述を渡す。変更時に別bindingのhandleを返すABIは不要である。poolの割当管理とcommandによる保持を、descriptor内容の更新から分ける。すべての呼出しは既存どおり呼び出し側で同期する。

## 検討した代替案

- 更新ごとに不変のdescriptor世代を作る方式は、過去のcommandへ古い値を保存できるが、変更していないslotの複製と割当が必要になるため採用しない。
- 使用完了が分かった場合だけ直接更新する方式は、通常経路に使用状況の追跡と分岐を追加するため採用しない。
- 更新時にGPU完了を待つ方式は、利用者が制御するCPU／GPUの並行実行を暗黙に止めるため採用しない。

## 結果と影響

登録変更に伴う全blockの再生成と世代管理を除き、共有heapとtableのblockを再利用できる。同期違反をライブラリが救済する保証はなく、適切な更新順序は利用者の責務になる。警告の有無によってrawの更新方式は変わらない。

検証は、同じtableの更新でbindingと割当数が変わらないこと、安全な更新順序でGPUが新しい値を読むこと、複数tableがpageを越えて独立すること、検証層の警告が更新・提出を阻止しないことを確認する。意図的にGPU使用中のdescriptorを上書きする実機テストは必須にせず、警告はCPU側の検証境界で確認する。
