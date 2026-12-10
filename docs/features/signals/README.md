# Markdownから実行するSignalsの仕様サンプル

このページのC#コードがサンプルとシナリオ検証の正本です。
GitHubでは通常のMarkdownとして読み、ローカルとCIでは同じコードを実行します。
今回はサイトの実行ビューではなく、「本文のコードが実際に動く」最小の縦切りです。

## 実行する

リポジトリルートで、`global.json`の.NET SDKを使います。
MarkdownをAdditionalFilesで読み、Source Generatorが実行例とxUnit Factをビルド時に生成します。
Pythonや事前生成コマンドは不要です。現在の共通実行例プロジェクトは2Dの例も含むため、
ビルドには[開発環境](../../development-environment.md)のSlangとその依存も必要です。

```sh
dotnet test tests/Tools/Lumyte.Documentation.Tests -c Release --filter FullyQualifiedName~default
```

テスト実行時にGPU・フォント・ブラウザーは使いません。

## 値と派生値を作る

`count`の2倍を派生値として定義し、Effectから購読します。
Effectは作成時にも実行されるため、最初の観測値は0です。

<!-- lumyte:run -->
```csharp
using Lumyte.Signals;

var count = Signal.Create(0);
Computed<int> doubled = Signal.Computed(() => count.Value * 2);
var observed = new List<int>();
using (SignalEffect effect = Signal.Effect(() => observed.Add(doubled.Value)))
{
    if (!observed.SequenceEqual([0]))
    {
        throw new InvalidOperationException("Initial observation must be 0.");
    }
```

## 複数の更新をまとめる

Batch内で1、2の順に更新します。購読側には中間値2を通知せず、
最終的な派生値4だけを通知することを検証します。
前のコードブロックと変数・スコープを共有します。

<!-- lumyte:run -->
```csharp
    Signal.Batch(() =>
    {
        count.Value = 1;
        count.Value = 2;
    });

    if (count.Value != 2 || doubled.Value != 4 || !observed.SequenceEqual([0, 4]))
    {
        throw new InvalidOperationException("Batch must deliver only the final derived value.");
    }
}
```

## 購読を解除してもモデルは使える

`using`を抜けるとEffectの購読を解除します。値を3に変えたとき、
派生値は6になりますが、解除済みの購読へ通知されないことを検証します。

<!-- lumyte:run -->
```csharp
count.Value = 3;
if (doubled.Value != 6 || !observed.SequenceEqual([0, 4]))
{
    throw new InvalidOperationException("Disposing the effect must stop observation, not the model.");
}

Console.WriteLine("PASS: initial observation, batched update, and subscription cleanup.");
```

本文はxUnit非依存の実行例メソッドに生成され、生成したFactから呼び出します。
期待結果の不一致はxUnitの失敗となり、コンパイルエラーはテスト実行前のビルドを失敗させます。
この段階では期待結果も実行例本体に含め、Assert専用ブロックの文法は導入しません。

## 書き方の範囲

- 実行するのは、専用HTMLコメント`<!-- lumyte:run -->`の直後にあるC#フェンスだけです。
  そのコメントはGitHubの表示には現れません。
- このページ全体が一つのプログラムです。ブロックは上から順に連結され、
  各ブロックだけでは閉じていないスコープもページ全体で閉じます。
  `using`ディレクティブはC#の規則に従って先頭に置きます。
- 通常の未指定コードブロックは説明専用です。
  初期化・操作・期待結果の区別は見出しとC#で表現し、独自のテストAPIは導入しません。
- 対象はトップレベルのバッククォート／チルダフェンスに限定します。
  リストや引用内への埋め込み、複数シナリオの分岐、MDXは未対応です。
  ページ内の独立した実行例の選択は[2D基本図形](../graphics/drawing2d/shapes.md)を参照してください。
- 生成物はコンパイラーが扱い、手書きのC#へ複製したりコミットしたりしません。
  `#line`によりコンパイル診断を元のMarkdownの行に対応させます。
- 実行は通常の.NETプロセスであり、サンドボックスではありません。
  信頼できるリポジトリのコードだけを実行してください。

既存の[Signalsサンプル](../../../samples/Lumyte.Signals.Sample/README.md)の
async変換・再取得の検証は維持し、この最初の例では置き換えません。
