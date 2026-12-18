# Cloudflare Pagesへのドキュメント公開

公開対象は、ホーム・利用ガイド・サンプル一覧・開発／設計の入口と、対話例の.NET Wasm hostです。
利用ガイドは`docs/features/`以下を機能別の目次とともに生成し、旧URLには移転案内を残します。
サイト生成はdotnetからMarkdigとRoslynを使って実行します。Nodeによるサイト生成は行いません。

## Cloudflareで用意するもの

### Pagesプロジェクト

Direct Uploadは方式の名前で、画面に同名のボタンがあるとは限りません。
公式手順ではWorkers & Pages → Create application → Get started → Drag and drop your filesへ進みます。
GitHubリポジトリ連携ではなく、ファイルをアップロードする側を選びます。
プロジェクト名の例は`lumyte-docs`、production branchは`main`です。名前が使用済みなら別の名前を選びます。
GitHub連携でCloudflare側にビルドさせる方式ではなく、GitHub Actionsの成果物をアップロードします。
独自ドメインは必須ではありません。

CLIを使う場合は、自分の端末でOAuthログインして作成できます。

```sh
npx wrangler@4.173.0 login
npx wrangler@4.173.0 pages project create lumyte-docs --production-branch main
```

Cloudflareの現在の公式案内は新規静的サイトにWorkers Static Assetsを推奨しています。
この構成では、PRプレビューについて合意したPagesのDirect Upload機能を使います。
Direct UploadプロジェクトからGit integrationへの切り替えはできないため、作成時に方式を確認してください。

### APIトークン

1. CloudflareのプロフィールからAPI Tokensへ進み、Create Tokenを選びます。
2. Custom tokenを作り、名前を`Lumyte Docs CI`などにします。
3. Permissionsに`Account / Cloudflare Pages / Edit`を追加します。
4. Account Resourcesは`Include / Specific account / 公開先のアカウント`に限定します。
5. GitHub hosted runnerのIPは固定でないため、IP制限を付ける場合は運用に合わせて設定します。
6. 必要に応じて有効期限を設定し、作成結果を安全な場所へ保存します。

Global API KeyやDNS編集権限は不要です。この権限はアカウント内のPagesに作用し、単一プロジェクトだけの権限ではありません。
トークンをDiscord・PR・リポジトリのファイルへ貼らないでください。

## GitHubへ保存する

`ikihiki/Lumyte`のSettings → Secrets and variables → Actionsで設定します。

- SecretsのNew repository secret:
  - `CLOUDFLARE_API_TOKEN`: 作成したトークン
- VariablesのNew repository variable:
  - `CLOUDFLARE_ACCOUNT_ID`: 公開先アカウントのAccount ID
  - `CLOUDFLARE_PAGES_PROJECT`: 作成済みPagesプロジェクトの正確な名前

Account IDはCloudflareの対象アカウント情報から確認します。Zone IDやメールアドレスではありません。
トークンを変更・失効させた場合はGitHub Secretも更新してください。

## 公開までの流れ

1. `Documentation site` workflowがPRのhead commitまたはmainから静的サイトを生成します。公開用トークンは渡しません。
2. `Deploy documentation to Cloudflare Pages`がmainの信頼済みコードだけをcheckoutします。
3. 成功した同一リポジトリのbuild、現在のPR／mainのSHA、workflow ID、artifactを照合します。
4. HTML／CSS／JS／Wasmと.NET runtimeの静的資源を上限付きで検査し、trustedなCSPヘッダーを加えます。PR由来のWorker、設定、redirect、symlinkは受け付けません。
5. 固定したWranglerで成果物だけをアップロードし、返された deployment と PR の固定 alias を照合し、job summaryとPRコメントへ固定URLを掲載します。
   summaryには個別deploymentへのリンクも残します。

同一リポジトリのPRは、ベースブランチがmain以外のスタックPRも含め、`pr-222`のようなbranch aliasを使います。本番は引き続きmainだけです。
公開処理自体は常にmainの信頼済みコードで実行し、PRのコードへ公開用トークンを渡しません。
PRを更新しても `https://pr-222.<project>.pages.dev` は変わらず、最後に公開成功した内容を表示します。
PRコメントもこの固定URLを案内します。新しいビルドが失敗した場合は前回の公開内容が残ります。
forkのPR、閉じたPR、古いSHA、失敗したbuildは公開しません。
PRのプレビューは、リンク・静的資源の検査と実際のWasmでの起動確認が済むと公開できます。
プレビューのURLは全件テストの成功を示すものではありません。
マージ前に `Documentation checks` の `documentation-tests`（掲載コード・統合）と `browser-regression`（同じ成果物でのブラウザー全件検査）も確認してください。
mainの本番公開は引き続き、これらのテストを含めた `Documentation site` の成功後に限ります。

初回は公開workflowと補助コードがmainに入っている必要があります。
PR内に新規追加したworkflowだけでは、公開権限を持つworkflow_runを安全に起動できません。
この初期導入PRの公開URLが必要なら、まず公開基盤をレビューしてmainへ導入し、その後に新しいbuildを実行します。
承認前にpull_request_targetでPRのコードを実行する回避策は使いません。

## URLと公開範囲

- 本番: `https://<project>.pages.dev`
- PR最新版のalias: `https://pr-222.<project>.pages.dev`
- 個別deployment: Cloudflareが返す`https://<hash>.<project>.pages.dev`

これらは例で、現在公開済みであることを示しません。初回公開後に実URLを確認してください。
プレビューは既定で公開です。閲覧を制限する場合はCloudflare Accessを設定してください。
今回は公開設定・有料機能・Accessポリシーを自動変更しません。

artifact検査は.NET Browser資源を許可し、CSPは同一originのscript、wasm-unsafe-eval、fetch、iframeだけを必要範囲で許可します。
通常のunsafe-evalやinline scriptは許可しません。現hostはsingle-thread Wasmで、COOP／COEPによるcross-origin isolationは要求しません。
公開検査はmainのコードなので、検査・CSPを先に更新してから対話サイトのPRを公開してください。

## ローカル確認

```sh
dotnet run --project tools/docs/Lumyte.Documentation.Site -c Release -- --publish-browser
dotnet test tests/Tools/Lumyte.Documentation.Tests -c Release
node --test tools/docs/deploy/deploy.test.mjs
```

サイト生成にnpmは不要です。Browser検証にはtools/docs/browser-testsの依存を別途インストールします。
CSPを含む検証サーバーを起動し、実WebGPUの画素と通常のDOM入力、リセット・停止・iframe再起動を確認します。
生成HTMLのリンクは公開対象のページ同士ならサイト内へ、それ以外は元コミット固定のGitHubへ向けます。

公式資料:

- [Preview deployments](https://developers.cloudflare.com/pages/configuration/preview-deployments/)
- [Direct Upload](https://developers.cloudflare.com/pages/get-started/direct-upload/)
- [CIからのアップロードとトークン権限](https://developers.cloudflare.com/pages/how-to/use-direct-upload-with-continuous-integration/)
