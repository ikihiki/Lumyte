# ドキュメントの静的サイト

Markdownの正本はdocs/features以下に維持し、markdown-itとhighlight.jsで3ページをHTMLへ変換する。
独自MarkdownパーサーやMDXは導入しない。ブラウザーでのC#実行はまだ含めない。

```sh
npm ci --ignore-scripts --prefix tools/docs
npm test --prefix tools/docs
node --test tools/docs/deploy/deploy.test.mjs
npm run build --prefix tools/docs
```

出力先はartifacts/documentation-site。生成物とnode_modulesはGit管理しない。
`prepare.mjs`のpagesが今回の公開対象一覧で、通常のドキュメントリンクを公開ルートまたはコミット固定のGitHubリンクへ変換する。
raw HTMLはレンダラーで無効化し、C#フェンス内のHTML風の文字はコードとして表示する。

Cloudflare公開手順・Secrets／Variables・初回main導入の条件は[設定ガイド](../../docs/site/cloudflare-pages.md)を参照する。
ビルドはトークンなしのPR job、公開はmainの信頼済みコードに分離する。
公開前に同じworkflow・repo・現在SHA・artifactを照合し、静的ファイル以外を拒否する。
wranglerはtools/docs/deployの独立したlockfileで固定し、公開jobはPR側のnpm scriptを実行しない。
既存のC#生成器・xUnitテスト・CPUレーンは変更しない。
