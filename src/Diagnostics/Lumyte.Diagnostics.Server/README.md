# 診断サーバー

ASP.NET Core / Kestrel で起動する診断サーバー。ゲーム側の接続とカタログを管理し、同梱のWeb UIまたはREST APIからOperationを要求する。ゲームは MagicOnion StreamingHub または HTTP 長いポーリングで受信し、同じ DI / Pump / Generator を使って実行する。

## 起動

.NET SDK はリポジトリの global.json に従う。ルートから実行する。ゲーム用と操作用に別の十分な長さの認証トークンを環境変数で設定する。値をログへ出力しない。

```sh
export LUMYTE_DIAGNOSTICS_GAME_TOKEN="$(openssl rand -hex 32)"
export LUMYTE_DIAGNOSTICS_OPERATOR_TOKEN="$(openssl rand -hex 32)"
dotnet run --project src/Diagnostics/Lumyte.Diagnostics.Server -c Release
```

この端末に設定した GameToken を、ゲームを起動する端末にも設定する。既定は **127.0.0.1:5000 の HTTP/1** と **127.0.0.1:5001 の HTTP/2**。後者はローカル開発用の h2c。ポートは LUMYTE_DIAGNOSTICS_HTTP_PORT / LUMYTE_DIAGNOSTICS_GRPC_PORT で変更できる。資格情報なし、両トークンが同じ、無効なポートでは起動を拒否する。

ブラウザーの別 Origin から利用する場合は LUMYTE_DIAGNOSTICS_ALLOWED_ORIGINS に許可する Origin をカンマ区切りで設定する。Authorization / Content-Type / X-Diagnostics-Session の CORS preflight に対応する。空ならcross-originを許可しない。同梱UIの認証とSignalR接続はこの設定によらず同じOrigin専用とする。

## Web UI

**[http://127.0.0.1:5000/](http://127.0.0.1:5000/)** を開き、起動時に設定したOperatorTokenを入力する。HTML・CSS・JavaScriptは診断サーバー自身が配信する。別のUIサーバー、npm install、NodeでのUIビルドは不要。Blazor Server（Interactive Server）とFluent UIを使う。Razorコンポーネントはassembly、自前CSSは埋め込みresource、Blazor／Fluent UIの資産はstatic web assetsとして同梱し、次のpublish成果物だけで起動できる。

```sh
dotnet publish src/Diagnostics/Lumyte.Diagnostics.Server -c Release -o artifacts/diagnostics-ui-server
dotnet artifacts/diagnostics-ui-server/Lumyte.Diagnostics.Server.dll
```

Aspire DashboardのResources・構造化ログ・相関移動を参考に、Resources一覧または左のゲーム一覧から対象を選び、OperationsまたはInputタブで公開された操作の引数を入力する。フォームはカタログのBoolean／Int64／Double／String、範囲、最大長、revision要件から生成する。操作名・サブシステムで検索でき、各画面のフォームは最大20操作に限定する。InputタブはOverrideInput権限の操作を表示する。サンプルではbutton=Jump、pressed=true、duration-ms=5000を入力して実行できる。返ったリースIDと成功・拒否結果を右のInspectorへ表示する。

Metrics／Logs／Tracesは選択したゲームの最新最大200件を表示し、名前・フィールド・Trace IDで検索できる。イベント名をクリックすると詳細を表示する。Int64はC#のlongで扱い、グラフはBigIntegerで差分を計算する。画面はDIの読み取りサービスから変更通知を購読し、連続変更を200 msでまとめる。SignalRはBlazorの画面差分を運び、ゲーム側のMagicOnion／HTTPには影響しない。カタログは接続構成の変更時、イベントは選択ゲームの更新時に読む。

操作用トークンはURLやブラウザーストレージへ保存しない。ログイン後はPath=/、SameSite=Strict、HttpOnly、固定30分のCookieを使う。ログイン・ログアウトのHTTPフォームはCSRF検証を行い、SignalRは認証と同一Originの検査を行う。ゲーム用トークン・SessionSecretを画面へ返さず、既存Bearer APIはCookieを受け付けない。ログインはサーバー全体で毎分10回、認証チケットは最大128個、Circuitは最大16個、切断したCircuitの保持は10秒に制限する。

切断時は購読と操作待機を取消し、接続復帰時に認証を確認して購読を再開する。操作は自動再送しない。認証期限切れとログアウトは同じログインに属するすべてのCircuitを失効させ、表示データを除く。ゲームで実行済み・配送済みの操作の巻き戻しは意味しない。ログアウトはInput操作の取消ではない。「ゲーム接続を終了」は画面上の確認後に接続を閉じ、その接続のリースをゲーム側で解除する。

ゲームが公開していない実入力の現在値、個別解除、オブジェクトグラフ、描画結果はUIで推測しない。構造化ログは最小レベルとTrace IDで絞り込み、表示を一時停止できる。停止中もサーバーの収集は続き、再開すると最新のスナップショットを表示する。Trace IDから関連Logs／Tracesへ移動でき、対象ゲーム・画面はURL path、Trace IDはqueryで共有・再読み込みできる。切断済みのリンク先を別ゲームへ自動変更しない。

Tracesは保持Spanの親子関係と処理時間を表示する。バーは最長Spanとの比率で、欠けた親は明示する。Metricsは名前・値の型・タグで分けた最新観測値と受信順のグラフを表示する。Counterの累積・レートやHistogram分布を推測しない。完全な時系列集約やwall-clockのTrace waterfall、OTLP受信、SQLストアは後続範囲。

### UI検証

統合テストでHTML・資産・CSP・Cookie／Bearer分離・CSRF・ログアウトとCookie再利用の拒否、両ゲーム通信方式の操作、200件の保持末尾と対象分離、Circuitとログインの上限、切断・再接続・認証失効による購読の取消を確認する。C#の表示モデルとフォームのテストでログ絞り込み、Span階層と循環、タグ別系列、Int64グラフの精度、duration、引数の型・範囲・長さ・revision、認証期限を確認する。

Chromiumを使う別プロセス検証は、上記のpublish後に次を実行する。ゲームサンプルのReleaseビルドも必要。Nodeはこの検証だけに使用する。CHROMEでChrome／Chromiumの実行ファイル、DOTNETでdotnetのパスを変更できる。

```sh
dotnet test tests/Diagnostics/Lumyte.Diagnostics.IntegrationTests -c Release
dotnet build samples/Lumyte.Documentation.Runner -c Release
node tools/diagnostics/verify-browser.mjs
```

一時トークンで公開サーバーをソースツリー外から起動し、実ブラウザーでログイン、BlazorのSignalR WebSocket、Fluent UIコンポーネント、生成フォーム、Input変更、Int64 Metric、Log／Trace相関、切断時解除、ログアウト、狭い画面での表示を確認する。複数リソースの分離、ログレベル、一時停止・再開、Traceリンクの再読み込み、親子Span、相関Logs、大きいInt64のグラフ、HTML文字列の安全な表示、別タブのCircuit失効も確認する。結果・スクリーンショット・ログはartifacts/test-results/diagnostics-uiへ出力する。CIのLinux x64でも実行する。[検証結果](../../../docs/diagnostics/results/browser-ui-processes.json)と[UI ADR](../../../docs/adr/diagnostics/DIAGNOSTICS-0002-server-hosted-ui.md)を参照する。

### GitHub Pagesで画面を見る

[画面プレビュー](https://ikihiki.github.io/Lumyte/) は、実際の診断サーバーをChromiumで操作して撮影した静的ギャラリーです。ダウンロードやローカル起動なしで、ページ・画面幅による絞り込みと画像の拡大表示ができます。サーバーを操作するライブデモではありません。

トップページからmainと各PRのギャラリーを選べます。mainは `main/`、同一リポジトリで開いているPRは `pr/26/` のように別のURLへ配置し、同時に掲載します。各ギャラリーから一覧へ戻れます。forkのPRは掲載対象に含めません。

CI全体が成功した実行のうち、取得可能な最新の `diagnostics-gallery` 成果物をPRごとに選びます。最新の変更が検証中・失敗中でも、前回成功した画面を保持し、最新CIの状態と撮影対象との差を一覧に表示します。撮影対象のコミットと撮影日時を確認でき、PRではマージ結果のコミットを撮影します。PRのHEADと撮影したマージコミットは別々に記録します。古い実行を再実行しても、新しい実行の成功画像を巻き戻しません。

`Diagnostic previews` workflowがmain上で全対象を集約し、`upload-pages-artifact` と `deploy-pages` でサイト全体を一度に公開します。CI完了時、毎日03:17 UTC、手動実行時に再集約します。収集から公開まで直列化し、PR同士の更新で他のPRの画面が消えることを防ぎます。閉じたPRは次回の再集約で除外します。定期実行だけの場合、GitHubの実行遅延を除き翌日までに反映します。

保存元はActionsの成果物で、保持期間は30日です。有効な成果物がない場合もPRを一覧に残して理由を表示しますが、画面へのリンクは表示しません。長期間更新していないPRやmainの画面を再掲載する場合はCIを再実行してください。成果物取得の予期しないエラーや検証失敗では公開を中止し、公開済みサイトを維持します。

`verify-browser.mjs` はログイン前、Resources、Overview、Input、Settingsの読み込み・保存・競合・狭い画面、AnimationのPlayback・状態機械・狭い画面、Renderingのcapture・詳細・狭い画面、Logs、Traces、Metricsを撮影し、成功時のみ `gallery.json` を出力します。ページ追加時は実画面の撮影シナリオと説明をこの一覧へ追加してください。

```sh
GITHUB_REPOSITORY=ikihiki/Lumyte PREVIEW_COMMIT="$(git rev-parse HEAD)" PREVIEW_LABEL="Local preview" \
  node tools/diagnostics/generate-gallery.mjs artifacts/test-results/diagnostics-ui artifacts/diagnostics-gallery
```

複数PRの集約は、GitHubを読み取れる `gh` とPython、Nodeを使って次のように再現できます。出力先は未作成または空のディレクトリを指定します。

```sh
python3 tools/diagnostics/collect-gallery-artifacts.py --repository ikihiki/Lumyte --output artifacts/gallery-inputs
node tools/diagnostics/assemble-gallery-site.mjs artifacts/gallery-inputs/catalog.json artifacts/diagnostics-site
python3 -m http.server 8000 --directory artifacts/diagnostics-site
```

公開するファイルは閲覧用HTML/CSS/JavaScript、撮影情報、検証済みの一覧・PNGのみです。集約処理はGitHub APIからPRとCIの所属を確認し、ZIPのパス・種類・サイズと画像を検証します。PR成果物のHTMLやJavaScriptは使わず、mainにある生成処理でJSONとPNGから作り直します。テストログ、失敗時のHTML、トークンは公開対象に含めません。

PagesのSourceはGitHub Actionsに設定します。公開ブランチへの生成物のコミットは行いません。公開処理はmain上で動くため、`github-pages` environmentのdeployment branch policyもmainだけの許可で複数PRに対応できます。PRの実行refを個別に許可する必要はありません。収集ジョブには読み取り権限だけを与え、Pages書き込み権限は公開ジョブだけに付与します。

初回は `.github/workflows/diagnostics-pages.yml` と集約スクリプトをmainへ取り込む必要があります。`workflow_run` と定期実行はdefault branchにworkflowが存在して初めて有効になります。取り込み後はmainで `Diagnostic previews` を手動実行するか、CIの完了を待ってください。このworkflowがまだmainにないPR内だけでは、自動公開は開始しません。

## ゲームを接続

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/diagnostics/remote.md#workflow magiconion http://127.0.0.1:5001 60
# 同じコードを HTTP で起動する場合
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/diagnostics/remote.md#workflow http http://127.0.0.1:5000 60
```

[ゲームサンプル](../../../docs/features/diagnostics/remote.md) を参照する。カタログは接続時に一括公開する。サーバーは protocolVersion = 1 を受け入れ、新しい SessionId と SessionSecret、許可する権限を返す。ゲーム用の enrollment トークンと、HTTP のセッション操作に必要な秘密の SessionSecret は別である。MagicOnion は参加済み Hub のセッションへ操作を限定する。

## 操作 API

OperatorToken で認証する。以下はシェル変数の値を表示せずに利用する例。

```sh
curl --fail --silent -H "Authorization: Bearer $LUMYTE_DIAGNOSTICS_OPERATOR_TOKEN" \
  http://127.0.0.1:5000/diagnostics/v1/sessions
```

返された sessionId を SESSION_ID に設定し、Input 操作を送る。RequestId は新しい論理操作ごとに生成する。

```sh
REQUEST_ID="$(python3 -c 'import uuid; print(uuid.uuid4())')"
curl --fail --silent -H "Authorization: Bearer $LUMYTE_DIAGNOSTICS_OPERATOR_TOKEN" \
  -H 'Content-Type: application/json' \
  -d "{\"requestId\":\"$REQUEST_ID\",\"subsystemId\":\"input\",\"operationId\":\"override-button\",\"arguments\":{\"button\":{\"kind\":3,\"string\":\"Jump\"},\"pressed\":{\"kind\":0,\"boolean\":true},\"duration-ms\":{\"kind\":1,\"int64\":\"1000\"}},\"timeoutMilliseconds\":5000}" \
  "http://127.0.0.1:5000/diagnostics/v1/sessions/$SESSION_ID/operations"
```

成功時は status = success と values.lease-id が返り、ゲーム端末で `Input state: Jump=True` を確認できる。長さ 1,000 ms のリースが切れると False に戻る。すべての Int64 は JSON で十進文字列にし、JavaScript の Number の精度に依存しない。kind は Boolean = 0 / Int64 = 1 / Double = 2 / String = 3。

| メソッド・パス | 呼び出し主体 | 動作 |
| --- | --- | --- |
| POST /diagnostics/v1/sessions | Game | 認証・バージョン確認・カタログ公開 |
| GET /diagnostics/v1/sessions | Operator | セッションとカタログ一覧。SessionSecret は含まない |
| GET /diagnostics/v1/sessions/{id}/commands | Game + SessionSecret | 2 秒の長いポーリングで未完了要求を配送 |
| POST /diagnostics/v1/sessions/{id}/messages | Game + SessionSecret | 結果・Telemetry・Heartbeat の受理 |
| DELETE /diagnostics/v1/sessions/{id} | Game + SessionSecret | 自分のセッション終了 |
| POST /diagnostics/v1/sessions/{id}/operations | Operator | 要求を配送し、RequestId に対応する結果を待つ |
| GET /diagnostics/v1/sessions/{id}/telemetry | Operator | 保持中の Metrics / Trace / Log のスナップショット |
| DELETE /diagnostics/v1/sessions/{id}/connection | Operator | 対象セッションを閉じる |

401 は認証失敗、403 は役割・セッション資格違反、404 はセッション消失、400 は不正なプロトコル入力。個別の操作拒否は JSON の status / code で返す。ActorId は認証済み主体からサーバーが設定し、利用者の自己申告を受け取らない。GamePermissions と OperatorPermissions が Operation の RequiredPermission を両方許可する場合に配送する。

## 上限と終了

- サーバー最大 64 セッション。カタログ 256 KiB、Invocation 64 KiB、HTTP 要求／gRPC メッセージ 4 MiB の上限。
- 各セッションの未完了操作 64 件、結果キャッシュ 256 件かつ Invocation の符号化サイズ合計 1 MiB。完了要求は期限から 30 秒後まで保持し、投入時に期限切れ完了エントリーを除去する。
- RequestId の同一内容・同一主体は元の結果を返す。Dictionary の順序を正規化し、異なる内容の ID 再利用は request-id-conflict。HTTP は結果の受理まで未完了要求を再配送でき、ゲームの Pump も重複を排除する。
- MessageId の受理結果を最大 1,024 件保持する。同じ内容は前の receipt を返し、異なる内容は message-id-conflict。永続化・無期限の exactly-once は提供しない。
- Telemetry は 1 バッチ最大 128 件。各セッション最大 1,024 件と推定保持量 4 MiB で古いイベントを取り除き、TelemetryDropped に数える。推定量は文字列とフィールド数を基にした予算で、実際の heap 使用量の測定値ではない。
- ゲームの共通エージェントは 100 ms ごとに収集キューを drain し、idle 時も 1 秒ごとに Heartbeat を送る。30 秒間通信がなければセッションを閉じる。期限・idle は 5 秒ごとの sweep でも確認する。
- 要求の結果が期限までに届かない場合は expired とする。副作用が実行されなかったという保証ではなく、結果が不明な操作を自動再実行しない。
- 通信終了で共通エージェントの RunAsync が完了する。ゲームの所有スレッドが Input の ReleaseSession と Pump.Deactivate を実行する。サンプルは finally でこの順序を保証する。

サーバーは loopback で動く開発用の in-memory 実装。外部 ID プロバイダー、TLS 公開ホスティング、永続保存・監査、GPU resource 内容・画像転送は後続範囲。HTTP クライアントと MagicOnion クライアントは、loopback 以外への平文認証送信を拒否する。

[実通信の検証結果・再現スクリプト](../../../docs/diagnostics/communication-verification.md) と [ADR](../../../docs/adr/diagnostics/DIAGNOSTICS-0001-diagnostics-transport.md) を参照する。

内部保持用のコピーは scalar / array / dictionary を直接コピーする。コピー目的の JSON 往復は行わない。List / Telemetry の外向きコピーは共有 lock の外へ移し、返却した権限・要求・結果を変更しても内部状態に影響しない。メッセージ重複の 1,024 件キャッシュは受信順の明示 FIFO で保持する。

### ページの追加

`/resources` は全ゲーム一覧、`/games/{sessionId}/overview` はゲーム概要です。
Engine、Telemetry、Operations のカテゴリと検索を共通シェルが提供します。
未接続のゲームのリンクを開いても別のゲームへ切り替えません。
詳細を選択したとき、または操作ページを開いたときに Inspector を表示します。

サーバーの起動時にページ定義を DI へ登録します。

```csharp
DiagnosticServerApplication.Create(args, ConfigureOptions, services =>
{
    services.AddSingleton(new DiagnosticPageDefinition(
        "physics", "Physics", "Engine", 5, "physics", typeof(PhysicsPage)));
});
```

`PhysicsPage` は任意の Razor コンポーネントです。通常の `@inject` と、
`[CascadingParameter] public DiagnosticPageContext Context { get; set; }` で
選択中のゲーム、保持イベント、認証済みの操作コールバックを利用できます。
`Context.Execute.InvokeAsync(invocation)` は共通シェルに結果を表示します。
RequiredSubsystem は公開カタログの ID と完全一致で判定し、未対応ページはナビゲーションに表示しません。
直接 URL を開いた場合には未対応状態を表示します。
Objects、UIは現在カタログと操作を表示する拡張枠です。
Rendering は以下のレンダーグラフ診断を表示します。GPU resource 内容や画像の公開プロトコルは今後追加します。

### アニメーションの診断

EngineカテゴリのAnimationページは、`animation`サブシステムの完全なschema version 1に対応します。一覧から明示登録された対象を選択し、種別、状態、位置Tick、速度、状態機械の現在状態を表示します。PlaybackのSeek、再生、Pause、Stop、速度変更と、状態機械の公開Trigger設定・全解除を実行できます。

一覧と状態は利用者が更新したときに読み取り、毎フレームpollingしません。切断、期限切れ、拒否された変更を自動再送しません。チャンネル値、骨、モーフウェイト、Compositionグラフ、タイムライン図は公開しません。登録と操作の詳細は[Lumyte.Diagnostics.Animation](../Lumyte.Diagnostics.Animation/README.md)を参照してください。

### レンダーグラフの診断

EngineカテゴリのRenderingページは、既定の`graphics.render-graph` moduleが公開するschema version 2のObserve操作に対応します。
ゲーム側で`AddRenderGraphDiagnostics<TPoint>()`を登録し、graphとdiagnostic pumpを同じ所有スレッドで実行してください。
独自のmodule IDで登録した場合は、Operationsページから同じ診断操作を実行できます。
GPU不要の[ゲームサンプル](../../../docs/features/diagnostics/remote.md)は`LUMYTE_DIAGNOSTICS_RENDER_GRAPH=1`で有効になります。

ページを開くと集計を一回取得します。「集計を1秒ごとに更新」を有効にすると、Compile／Record件数、CPU平均・最大時間、失敗件数、保持状況を1秒間隔で読み取ります。
これらはゲームscope開始以来の累積集計で、時間はCPU処理時間です。

Graph名を指定して「次の実行をキャプチャ」を押すと、一致する次回Compileを一度だけ保存します。名前を空欄にすると次の任意graphが対象です。
既知のCapture IDから保存期限内のcaptureを開くこともできます。
対象の取得とRecord完了を確認するため、pending／capturing／compiledの状態は最大30回、1秒間隔で確認します。
「自動確認を停止」はUIの読み取りを止める操作で、ゲーム側のcapture要求は取り消しません。以降は「状態を更新」で確認できます。
`compiled`は構造の保存、`recorded`はCPUでのコマンド記録完了を表し、GPUの完了を表しません。

Passes／Resources／Dependencies／Barriersの4タブを10行ずつ取得します。前後のページ移動とIndex指定に対応し、フレームが進んでも同じCapture IDの構造を参照します。
PassesのIndexは宣言順で、Execution indexと依存関係・barrierのPass番号はculling後の実行順です。
Resourcesのバーはgraph内で最初から最後に使用する実行Passの範囲を示します。GPU allocationの寿命やサイズではありません。
Export barrierはgraph末尾の外部利用への同期として表示します。期限切れ・容量による削除・上限超過は画面に理由を表示します。

保持上限、captureの状態、APIの詳細は[Lumyte.Diagnostics.RenderGraph](../Lumyte.Diagnostics.RenderGraph/README.md)を参照してください。

Renderingの設計判断は[ADR-DIAGNOSTICS-0004](../../../docs/adr/diagnostics/DIAGNOSTICS-0004-render-graph-inspection-ui.md)を参照してください。

### 設定の診断

ゲームが`AddSettingsDiagnostics<T, TPoint>`で登録した`settings.{moduleId}`のカタログを、
EngineカテゴリのSettingsページに表示します。設定が未公開のゲームにはナビゲーションを表示しません。
設定システムのログを折りたたんで表示し、read-treeでモデル全体をツリーとして読み込みます。
ログを開いたときは高さ240pxの内部スクロール領域になり、下端をドラッグして120pxから画面高の70%まで変更できます。
設定ログと通常のLogsページは共通の`LogViewer`を使います。固定高の仮想化行、全文検索、経過時刻列の表示切替、選択ログの構造化フィールド表示を提供します。
ツールバーの保存はsave-treeを開始し、戻されたjob-idをsave-resultへ自動で渡してSavedを確認してから再読み込みします。
個々の設定値や保存完了をサーバー側で推測せず、ゲーム側の検証と競合制御を使用します。
登録方法は[設定診断API](../Lumyte.Diagnostics.Settings/README.md)を参照してください。
