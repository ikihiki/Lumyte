# Cloudflare Pagesへのドキュメント公開

現在の公開対象は、入口・Signals・2D基本図形の静的HTMLとC#コードです。
Wasm、ページ内の2D描画、ポインター操作はまだ含みません。生成はmarkdown-it、コード色付けはhighlight.jsを使います。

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
4. HTML／CSSだけを検査し、trustedなCSPヘッダーを加えます。PR由来のWorker、設定、redirect、symlinkは受け付けません。
5. 固定したWranglerで成果物だけをアップロードし、返された実際のURLをjob summaryとPRコメントへ掲載します。

同一リポジトリのPRは`pr-222`のようなbranch aliasを使い、本番はmainです。
forkのPR、閉じたPR、古いSHA、失敗したbuildは公開しません。
PRコメントのURLは文書プレビューであり、全体のC#テスト成功を示すものではありません。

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

現在のartifact検査とCSPはJavaScriptを実行しない静的ページ専用です。
将来Wasm hostを追加する際は、許可するファイル形式、CSP、必要なcross-origin isolationを別途設計します。

## ローカル確認

```sh
npm ci --ignore-scripts --prefix tools/docs
npm test --prefix tools/docs
node --test tools/docs/deploy/deploy.test.mjs
npm run build --prefix tools/docs
python3 -m http.server 8000 --directory artifacts/documentation-site
```

Pythonはローカル閲覧用の任意サーバーとして使うだけで、文書コード生成やサイト生成には不要です。
生成HTMLのリンクは公開対象のページ同士ならサイト内へ、それ以外は元コミット固定のGitHubへ向けます。

公式資料:

- [Preview deployments](https://developers.cloudflare.com/pages/configuration/preview-deployments/)
- [Direct Upload](https://developers.cloudflare.com/pages/get-started/direct-upload/)
- [CIからのアップロードとトークン権限](https://developers.cloudflare.com/pages/how-to/use-direct-upload-with-continuous-integration/)
