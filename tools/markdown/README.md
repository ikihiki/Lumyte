# ADR の Markdown 検査

通常の `mise run check-markdown` と CI の `CheckMarkdown` で、標準 Markdown 規則と ADR 専用規則を実行する。ADR 専用規則は `docs/adr/**/*.md` にだけ適用する。

| 規則 | 検査する内容 |
| --- | --- |
| LMADR001 | ファイル名・カテゴリとタイトルの一致、識別子の重複、状態の5値、実在する日付、基準SHA、必須見出しの順序 |
| LMADR002 | 「決定」内の「利用者の変更前・変更後」と、その説明がAPI差分より先にあること |
| LMADR003 | 具体的なPR・Issue番号、不許可の外部参照、相対ADRリンクの存在、ソースリンクのSHA固定 |

コードフェンス内のサンプルは本文の検査対象にしない。テンプレート内の見出しで必須項目を満たすこともできない。内部変更は「利用者の変更前・変更後」の節で記述が変わらない旨を説明でき、同じコードを二度掲載する必要はない。

## 既存 ADR の段階的な移行

`adr-legacy.json` は導入時の main `fbc81051cbf0f4aa5d996237543765e02b8cfa5c` にある ADR の SHA-256 を固定している。改行コードをLFへ正規化した本文が一致する間だけ、ADR専用規則を免除する。標準 Markdown 規則は常に実行する。

新規ファイルと本文を変更したファイルは免除されない。ファイル名の変更、front matterやコメントの追加でも免除は失効する。既存の採用判断を一括で書き換えることなく、修正する文書から新しい書式へ移行するための仕組みである。過去の重複識別子が別カテゴリの修正を妨げることはないが、新規・修正ファイル自身の識別子が衝突すれば拒否する。

この一覧を現在の作業ツリーから再生成してlintを通さない。追加・ハッシュ更新は通常の文書修正に含めず、移行方針の変更としてレビューする。移行が完了したファイルの項目は削除できる。

## 規則のテスト

リポジトリで固定した markdownlint-cli2 の依存を使い、実際の Markdown パーサーを通して検証する。

```sh
node tools/markdown/adr-rules.test.mjs
```

通常は `mise which markdownlint-cli2` からパッケージを解決する。別の場所に同じ版を用意した場合は、`MARKDOWNLINT_CLI2` にCLIの実行ファイルを指定する。リポジトリへ追加のnpm依存をインストールする必要はない。

## レビューで確認する内容

lintは文章の意味や設計判断の正しさを判定しない。特に、利用例が同じ目的の変更前後か、必要な所有権や失敗条件を省いていないか、過去ADRが基準コミットに存在するか、ソースの説明がその時点のコードと一致するかはレビューで確認する。

Gitの履歴取得やネットワーク通信はlint中に行わない。浅いcheckoutでも書式検査は同じように実行できる。基準SHAの存在・一意性、参照時点、ソースURLのファイル実在は、レビュー時にGitで確認する。識別子や節名の単なる本文への言及から、将来の判断への依存を自動で判定することもしない。

## 実行可能なMarkdownの最小例

[Signalsの例](../../docs/features/signals/README.md)では、本文に直接書いたC#を
`run_example.py`で抽出し、通常の.NETプログラムとしてコンパイル・実行する。
生成物は`artifacts/markdown-examples/`以下に置き、製品コードは明示したProjectReferenceで参照する。
MarkdownのC#と別ファイルのサンプルコードを二重管理しない。

既存候補の[Try .NET](https://github.com/dotnet/try)はretiringの案内があり、
[MarkdownSnippets](https://github.com/SimonCropp/MarkdownSnippets)はコードからMarkdownへの同期が主目的で、
今回のMarkdown正本の実行とは方向が異なる。この試作ではトップレベルの明示フェンスだけを扱う
小さな抽出処理を用意し、汎用Markdownパーサーやサイト生成器は導入しない。

```sh
python3 -m unittest discover -s tools/markdown -p test_run_example.py -v
python3 -m unittest discover -s tools/markdown -p test_example_execution.py -v
```

後者は実際のSDKを使い、成功・期待結果の不一致・コンパイルエラーと元Markdown行の対応を検証する。
SDKをPATHで指定できない場合は`LUMYTE_EXAMPLE_DOTNET`に実行ファイルを指定する。
`.github/workflows/markdown-examples.yml`もこの2つを実行する。
既存のCPU／integration／GPUレーンやSignalsのsample・AOT検証は変更しない。

### 同じページの独立例

[2D基本図形](../../docs/features/graphics/drawing2d/shapes.md)は、
`lumyte:example id=rectangle`と`lumyte:example id=circle`で実行単位を分ける。
実行例IDはページ内で一意とし、CLIの`--example`で一つを選ぶ。
後続の`lumyte:run`は直前の実行例に属し、その例の中だけで変数・スコープを共有する。
生成ディレクトリも文書パスと実行例IDで分け、別の例のソースが混ざらないようにする。

Drawing2DはCPU記録だけの例でも、製品のビルドにSlangとその依存を要求する。
専用の軽量Signals jobへその依存を持ち込まず、2Dの実行検証は既存Linux x64 native buildの後に行う。

```sh
python3 -m unittest discover -s tools/markdown -p test_drawing_example.py -v
```

この段階では、サイト内の独立描画ビュー、入力配送、プレビュー画像生成は実装しない。
