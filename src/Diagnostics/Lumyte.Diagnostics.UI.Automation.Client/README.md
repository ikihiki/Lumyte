# Lumyte.Diagnostics.UI.Automation.Client

既存Diagnosticsサービスへ接続する外部C# clientです。Operator認証とBaseAddressを設定したHttpClientを借用します。ゲーム用token、Widget型、native backendを必要としません。

```csharp
await using var client = new UiAutomationDiagnosticsClient(http, sessionId);
var target = (await client.ListTargetsAsync()).Single(x => x.Name == "settings");
await using var control = await client.AcquireControlAsync(target.Id);
await control.Page.GetByRole("button", name: "保存").ClickAsync();
await control.Page.Expect(control.Page.GetByTestId("saved-indicator")).ToBeVisibleAsync();
await control.Page.GetByTestId("save").PressAsync("Enter");
byte[] png = await control.Page.ScreenshotAsync();
```

ゲーム接続がHTTPかMagicOnionかにかかわらず、Operatorは既存のHTTPサービスAPIを利用します。最初にschema version、Operation ID、権限、traffic、引数・結果fieldと制約をcatalogで照合します。外側のDiagnosticValueのInt64文字列と、内側planJsonの数値を混同しません。

`client.Page(targetId)`は観測専用です。入力はcontrol.Pageでだけ呼べます。Locatorは同じpage内でscopeを連結でき、Expectに別pageのLocatorは渡せません。入力の待機とassertionはゲーム側の一つのJobで実行し、clientがクリックを繰り返す方式ではありません。

controlは1秒ごとに更新し、同じcontrolの並列入力を拒否します。RPCの再試行は同じRequestId・本文・Sequence・配送期限で一度だけ行います。応答が不明ならoutcome-unknownとInputMayHaveBeenSentを報告し、新しいSequence/control/sessionで操作を再実行しません。callbackの失敗や画面変更も、クリックの再送で解決しません。

高水準呼出は既定30秒の一つの期限に受付・状態照会・artifact取得を含めます。ゲームJob期限は既定5秒、最大10秒で別に固定されます。状態pollは250ms以上、Stream RPCは1秒以下です。artifactはoffset・ID・byte数・全体サイズ・SHA-256を検査し、hashが一致するまで成功結果として返しません。

成功した高水準操作はForgetで保持枠を返します。低水準のStartAsync／StartObservationAsyncはUiRemoteJobを返し、GetStatusAsync／WaitAsync／CancelAsync／DownloadArtifactAsync／ReleaseAsyncで管理します。Cancelは受付まで、Waitはhostの後処理完了までです。失敗した高水準操作のJobIdからは`client.Job(jobId, inputJob: true)`等で保持中のstatusとtraceを回収できます。artifactを読むOperatorにはObserve権限が必要です。

DisposeAsyncは更新を止め、進行中renewを回収し、Revisionを確認してcontrolを解放します。通信断では既定5秒の終了期限で結果不明を報告し、ゲーム側のlease失効を最終解除手段とします。HttpClientやゲーム接続を閉じて他Actorへ影響させません。

[設計](../../../docs/adr/ui/UI-0010-diagnostics-ui-automation.md)／[実行例](../../../docs/features/diagnostics/ui-operator.md)

Popupのtarget metadataはParentTargetId、PopupId、ControlGroupIdを含みます。同じgroupの子はcontrol.PageFor(childTargetId)で明示選択し、既存controlのheartbeatとSequenceを使います。所属・許可はサーバーが毎回検証します。この版のContracts/Clientを同時に更新してください。

## スクロール

明示的なcontrolのPage.GetByTestIdで得たlocatorからScrollAsyncへUiRemotePointの符号付き論理pixel差分を渡せます。
schemaVersion 5のscroll計画を通常wheel入力leaseで実行し、Observe pageでは入力できません。
既存snapshotのフィールドは変えず、scroll部品のroleはnoneへ投影するため旧読取器でも処理できます。

Schema 6のSetValueAsync/SetRangeAsyncは対応catalogを確認してから、通常のOverrideInput/control leaseで一回だけ操作する。Observe pageは数値入力も拒否する。数値snapshotは本文取得ではなく、NumericBoxのFillと本文検査の許可は既存の別契約を維持する。

## 操作側での動画作成

Operatorを実行するマシンに、`libvpx`エンコーダーを含むFFmpegを用意します。
FFmpegはこのパッケージに同梱せず、ゲーム側への導入も不要です。
`FfmpegPath`で操作側の実行ファイルを指定できます。

```csharp
// clientとtargetは上記の接続・対象発見で取得済み。
await using var recording = await client.Page(target.Id).StartRecordingAsync(
    "settings-demo.webm",
    new UiVideoRecordingOptions
    {
        FfmpegPath = "ffmpeg",
        FramesPerSecond = 30,
        SampleInterval = TimeSpan.FromMilliseconds(250),
        MaximumDuration = TimeSpan.FromSeconds(60),
        Width = 1280,
        Height = 720
    });

await control.Page.GetByTestId("save").ClickAsync();
await control.Page.Expect(control.Page.GetByTestId("saved-indicator")).ToBeVisibleAsync();
UiVideoRecordingResult video = await recording.StopAsync();
Console.WriteLine($"{video.Path}: samples={video.CapturedFrames}, frames={video.EncodedFrames}");
```

開始は最初のPNGを取得してエンコーダーへ渡すまで待ちます。
操作は従来のcontrol leaseを使い、録画だけでは入力権を取得しません。
録画は既存の`ScreenshotAsync`を逐次呼び出すため、Observe権限・対象の
`AllowScreenshots`・所有者検証・チャンク上限・SHA-256検証をそのまま適用します。
注釈なしの録画では新しいOperationを要求せず、ゲーム側の動画artifactも追加しません。

**これはスクリーンショットをサンプリングする初期実装です。**
出力30fpsは毎秒30枚の実画面取得を保証しません。
実際の取得頻度はSampleIntervalに加え、ジョブpoll・PNG転送・エンコード時間に依存します。
操作側の受信時刻に基づいて前の画像を繰り返し、待ち時間を短縮せず動画化します。
短いアニメーションや取得間隔内の操作は映らないことがあります。
GPUフレーム単位の連続ストリーム、決定的な固定時間刻み出力、音声には対応しません。

`StopAsync`は進行中の観測を取り消し、最後の状態を再取得して1フレーム追加します。
通信の取消後処理・最終取得・エンコードの待ち時間は録画時間へ加えません。
停止直前のサンプルと終端フレームによるフレーム単位の端数は残ります。
最大時間での自動終了は再取得せず最後の取得済み画像で補完します。
途中の取得・エンコード失敗は`Completion`と`StopAsync`から取得できます。
停止の待機だけを取り消しても録画の終了処理は継続します。
開始に渡したCancellationTokenの取消、または停止前の`DisposeAsync`は録画を中断し、
プロセスと一時出力を回収します。Disposeだけでは完成動画を保存しません。

出力は無音のWebM/VP8で、サイズの異なる画像は指定サイズにレターボックスで収めます。
保存先は操作側のパスです。既存ファイルは上書きしません。
同じ親ディレクトリの一時領域へ書き、正常終了後にだけ完成ファイルへ移動します。
既定の出力上限は64MiBで、書き込み前と公開前に検査します。
エンコーダー内のバッファにより一時ファイルは上限を超える場合がありますが、
上限超過の動画を完成ファイルとして公開しません。
エンコーダーの各書き込みと終了処理には既定10秒の期限を適用します。
録画中のメモリはフレーム数に比例して蓄積せず、PNG数枚分と通信・エンコーダーのバッファに限定します。

対象範囲は既存Screenshotの描画対象と同じです。
別ウィンドウのPopup合成、ブラウザーのbackground制限の解除、未対応hostの画像取得は追加しません。
Browser上のゲームでも既存DiagnosticsからPNGを取得できる構成なら、デスクトップ側Operatorが
同じAPIでエンコードできます。ブラウザー内のOperatorからFFmpegを起動する機能ではありません。

## 操作・実行結果の動画注釈

`UiVideoRecordingOptions.Annotations`を指定すると、同じclient・TargetIdで行った高水準の
操作と検証を自動で動画へ合成します。注釈は既定で無効です。
操作用Pageと観測用Pageが別インスタンスでも、同じTargetIdなら関連付けます。

```csharp
var editor = control.Page.GetByTestId("editor").WithVideoLabel("入力欄");
var options = new UiVideoRecordingOptions
{
    Annotations = new UiVideoAnnotationOptions
    {
        Show = UiVideoAnnotationFeatures.ActionText
             | UiVideoAnnotationFeatures.AssertionText
             | UiVideoAnnotationFeatures.TargetOutline
             | UiVideoAnnotationFeatures.ClickIndicator
    }
};
await using var video = await client.Page(target.Id).StartRecordingAsync("annotated.webm", options);
await video.StepAsync("編集を確認する", async token =>
{
    await editor.FillAsync("demo", token);
    await editor.PressAsync("Backspace", cancellationToken: token);
    await control.Page.Expect(editor).ToHaveValueAsync("dem", token);
});
await video.StopAsync();
```

`WithVideoLabel`は不変のLocatorを返し、検索・通常入力・計画JSONを変えません。
ラベルとStep名は公開動画の文言です。秘密値を指定しないでください。
ラベル未指定時は操作の一般名だけを使い、検索値・対象名・入力本文・期待する本文を字幕へ流しません。
通常文字キーはRedactedとして記録し、字幕でも非表示にします。
Enter・Tab・Backspace・Deleteなどの制御キーと修飾キーは、実際の配送情報から表示します。
**元画面に表示された文字を自動でぼかす機能ではありません。**

`StepAsync`は処理を一度だけ呼び、例外・取消をそのまま返します。
同じ録画での並列・入れ子のStepは拒否します。読みやすくするための入力待機や再送は追加しません。
短い操作も判別できるよう、直近三件の実行結果を設定期間だけ残します。
低水準のStartAsync呼出は自動字幕の対象外で、`UiRemoteJob.GetExecutionAsync`から情報を取得できます。

ゲーム側の追加Operation `execution-get`はObserve権限と元JobのActor/Session所有者を検証します。
ジョブごとに最大32イベント、描画メタデータは最大64対象、JSONは32768文字に制限します。
上限超過分はDroppedEventsで明示し、不完全な実行情報から座標表示を作りません。
既存の入力結果・failure trace・plan schemaは変更しません。
古いゲームや権限の異なるcatalogでは、注釈開始をFFmpeg起動前に拒否します。

クリック・キー配送は共通の通常入力送信点、Fillは実際の編集呼出点、検証は条件成立後に記録します。
字幕の「要求送信」と「実行結果」を区別し、実行結果の表示開始は操作側が結果を受け取った時点です。
ゲームの入力瞬間と動画フレームの完全な時刻同期を保証するものではありません。
枠・マークには実行時の対象矩形・実クリック座標を使い、描画時メタデータと
surface ID・element ID・viewport・矩形が一致する出力フレームだけへ描きます。
レターボックスと非等方のpixel scaleも変換します。推測の中心座標は使いません。

`IUiAutomationFrameScreenshotHost`は、PNGと同じ同期的なRecordで取得したsnapshotを返す任意契約です。
通常アプリのnative readbackと診断用offscreenサンプルに対応し、切り抜き・未対応ホスト・
遷移中の対象・メタデータ取得失敗・位置変更では字幕だけに落とします。
この情報取得はUIの通常入力経路を置き換えません。

合成には操作側FFmpegのlibass字幕filterと、日本語を表示できるフォントが必要です。
字幕はデータファイルへ安全に符号化し、ユーザー文言をFFmpegの引数やfilter式へ埋め込みません。
停止時に操作側で二回目のエンコードを行うため、一時ディスクは動画二本分を使う場合があります。
完成出力の上限・上書き禁止・取消時回収は注釈ありでも継続します。
注釈取得・合成に失敗した場合は完成動画を公開しませんが、UI操作の自動再実行もしません。

### ドラッグのポインター注釈

Annotations.ShowにUiVideoAnnotationFeatures.PointerTrailを明示指定すると、
recording.AnnotatePointer(actualTarget, actualPosition, phase)で観測済みの入力位置を渡せます。
UiVideoPointerPhase.Down / Move / Up / Cancelは注釈だけで、UI入力は送りません。
実際の入力配送点で取得したsurface座標・対象geometryを、単一ポインターの順序を保って渡してください。
OSカーソル取得やremoteのdrag命令を追加するAPIではありません。

押下中はオレンジ、解放後は水色のポインターを表示し、直近16点までのドラッグ軌跡を重ねます。
対象geometryの変更では古い軌跡だけを破棄し、押下状態はUpまたはCancelまで保持します。
Cancelでは押下状態と軌跡を破棄し、二秒間新しい観測がない場合は新しい画像への表示を止めます。
未消費観測は4096件までで、超過は失敗として報告し、不完全な注釈付き動画を公開しません。
クリック同様、実描画のsurface・element・viewport・矩形が一致しない場合は位置を推測しません。

注釈は新しいPNGを受け取った時点で固定し、同じPNGを繰り返す出力フレームの上でカーソルだけを動かしません。
受付時刻を使うため入力の過去時刻への遡及はしません。画像との厳密な一致が必要なアダプターは、
同じ描画採取時点のポインター観測を、新しい画像が取得される前に渡してください。
デモでは同じUI owner上の描画採取時点で観測を渡し、通常の押下・移動・解放を録画しています。
