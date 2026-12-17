using System.Net;
using System.Text;
using System.Text.Json;

namespace Lumyte.Documentation.Site;

/// <summary>Builds the reader-facing hierarchy independently of source file locations.</summary>
public static class SiteNavigation
{
    private static readonly (string Key, string Name)[] _categories =
    [
        ("signals", "状態とリアクティブ処理"), ("composition", "宣言的な構成"),
        ("ui", "UI・アプリケーション"), ("graphics", "グラフィックス・描画"),
        ("maps", "地図"), ("animation", "アニメーション"), ("audio", "オーディオ"),
        ("input", "入力"), ("platform", "ウィンドウ・プラットフォーム"),
        ("resources", "リソース"), ("execution", "実行基盤"),
        ("pipelines", "パイプライン"), ("state-machines", "状態機械"),
        ("mathematics", "数学"), ("diagnostics", "診断"), ("development", "開発用ツール"),
    ];

    // Keep the learning order, labels and task descriptions identical in the index and sidebar.
    private static readonly (string Name, (string Page, string Task)[] Topics)[] _uiSections =
    [
        ("はじめに", [
            ("getting-started", "最初のクリックから表示の更新まで"),
            ("overview", "Widget・Element・ホストの役割を知る"),
            ("showcase", "動く完成例から題材を選ぶ"),
        ]),
        ("チュートリアル：設定画面", [
            ("tutorial", "完成版を触ってから全9回で作る"),
            ("tutorial/screen", "見出しと項目を置く"),
            ("tutorial/layout", "外周と列の余白を分ける"),
            ("tutorial/actions", "イベントで Signal に書き込む"),
            ("tutorial/state", "通知と消音の表示を揃える"),
            ("tutorial/inputs", "数値とつまみを同期する"),
            ("tutorial/reuse", "通知音と音楽の調整を分ける"),
            ("tutorial/draft", "保存と取り消しを作る"),
            ("tutorial/navigation", "入力を残して表示を切り替える"),
            ("tutorial/launch", "同じ画面を二つの環境で実行する"),
        ]),
        ("チュートリアル：応用", [
            ("tutorial/products", "在庫と検索、並べ替え、詳細をつなぐ"),
            ("tutorial/game", "HUD からポーズと設定へ移る"),
        ]),
        ("UI の記述", [
            ("concepts/declarative", "引数、子とスロットを読み解く"),
            ("concepts/structure", "データを絞り込んで行を作る"),
            ("functions", "普通の関数と関数コンポーネントを使い分ける"),
        ]),
        ("インタラクション", [
            ("concepts/state", "イベントで表示を変える"),
            ("concepts/input", "フォーカスを移して決定する"),
        ]),
        ("状態の管理", [
            ("concepts/sharing", "独立・共有・導出を比べる"),
            ("concepts/lifecycle", "状態の保持・リセットと Context を試す"),
        ]),
        ("レイアウトとスタイリング", [
            ("layout", "余白を取り、部品を並べる"),
            ("concepts/layout", "サイズとクリック範囲を揃える"),
            ("styling", "文字・配色・枠・余白を調整する"),
        ]),
        ("レシピ集", [
            ("recipes", "複数の部品を組み合わせる"),
        ]),
        ("入力と表示", [
            ("controls", "オンとオフを切り替える"),
            ("numeric", "数値の範囲と刻みを決める"),
            ("media", "画像や進捗を表示する"),
            ("charts/line-chart", "複数の値を折れ線で比較する"),
            ("text-editing", "Windowsで文字を入力する"),
        ]),
        ("一覧と大量データ", [
            ("collections", "候補から一つ選ぶ"),
            ("scroll", "表示範囲を移動する"),
            ("virtualization", "見える行だけを作る"),
            ("tree-view", "階層を展開する"),
            ("data-grid", "列を揃えて表を作る"),
        ]),
        ("表示の切り替えと重ね合わせ", [
            ("tabs", "タブで内容を切り替える"),
            ("popup", "一時的な表示とフォーカスを管理する"),
            ("menus", "操作の候補やヒントを見せる"),
            ("dialogs", "確認を求める、結果を知らせる"),
        ]),
        ("ページと遷移", [
            ("navigation", "ホームから詳細画面へ進む"),
            ("navigation-browser", "ブラウザーでページを切り替える"),
            ("pages", "画面ごとに必要なサービスを渡す"),
            ("pages-browser", "設定を引き継いだまま詳細ページを開く"),
            ("transitions", "画面の出入りをアニメーションにする"),
            ("transitions-browser", "ブラウザーで遷移の途中を確認する"),
        ]),
        ("アプリケーションとホスト", [
            ("application-browser", "ブラウザーで標準ホストを使う"),
            ("desktop", "デスクトップで起動する"),
            ("webview", "準備前の要求を保留する"),
            ("webview-cef", "CEF でページを埋め込む"),
        ]),
        ("テストとデバッグ", [
            ("headless", "ウィンドウなしで入力と配置を確かめる"),
            ("automation-host", "自動操作を実行する"),
            ("capture-diagnostics", "描画診断を受け取る"),
            ("troubleshooting", "症状と対処を確認する"),
        ]),
        ("高度なトピック", [
            ("browser", "ブラウザーの入力と描画を自分でつなぐ"),
            ("rendering", "ネイティブの描画ループに組み込む"),
            ("contracts", "ホストが共有する型を調べる"),
        ]),
        ("リファレンス", [
            ("components", "見た目と名前で選ぶ"),
            ("api", "引数と宣言を名前から引く"),
            ("charts/reference", "チャートの引数・座標・選択状態を調べる"),
        ]),
        ("部品：基本と表示", [
            ("components/button", "保存や送信などの操作を実行します"),
            ("components/text", "編集しない文字を表示します"),
            ("components/image", "準備済みの画像を表示します"),
            ("components/icon", "小さな図形を決まった領域に収めて表示します"),
            ("components/rectangle", "色面を描きます"),
            ("components/separator", "異なるグループを一本の線で分けます"),
            ("components/busy-indicator", "残り時間や総数がまだ分からないことを示します"),
            ("components/progress-bar", "完了量が分かる処理の進み具合を示します"),
            ("components/line-chart", "数値の組を線で結び、推移を比較します"),
        ]),
        ("部品：入力と選択", [
            ("components/switch", "通知など、切り替えると即座に反映される二択です"),
            ("components/check-box", "独立した項目の確認や複数選択に使います"),
            ("components/radio-group", "候補のうち一つだけを有効にします"),
            ("components/radio-button", "RadioGroup の中で一つの候補を表します"),
            ("components/toggle-button", "お気に入りのように、押した後も選択が残るボタンです"),
            ("components/slider", "音量のような値を範囲から選びます"),
            ("components/range-slider", "価格帯など、下端と上端を一つの範囲として操作します"),
            ("components/numeric-box", "金額や倍率をキーボードから正確に指定します"),
            ("components/text-box", "ユーザーが編集できる文字列を扱います"),
            ("components/ime-candidate-view", "変換中の候補一覧をアプリ側で表示します"),
        ]),
        ("部品：レイアウト", [
            ("components/stack", "設定の項目を順番に並べます"),
            ("components/flex", "限られた幅を子に分けます"),
            ("components/grid", "項目名と値を複数行で揃えます"),
            ("components/wrap", "タグなどを幅に収まるだけ一行に並べます"),
            ("components/panel", "背景の上にラベルなどを重ねます"),
            ("components/sized-box", "余白や固定寸法の領域を確保します"),
            ("components/scroll-view", "決まった大きさの枠で長い内容を表示します"),
            ("components/scroll-bar", "表示領域の位置を別の部品から変更します"),
        ]),
        ("部品：一覧とデータ", [
            ("components/items-repeater", "同じ形式を繰り返し、選択を必要としない一覧を作ります"),
            ("components/list-box", "全候補を並べて比較し、一つを選択します"),
            ("components/combo-box", "普段は選択結果だけを表示し、必要なときだけ候補を開きます"),
            ("components/tree-view", "フォルダーとファイルなど、親子関係と開閉状態を示します"),
            ("components/data-grid", "商品名・価格・在庫を行と列で比較します"),
        ]),
        ("部品：切り替えと通知", [
            ("components/tab-view", "同じ領域で複数の内容を切り替えます"),
            ("components/tab-item", "一つの見出しと切り替え先の内容を組にします"),
            ("components/expander", "概要を残したまま補足を開閉します"),
            ("components/menu", "保存と印刷のように複数の命令を並べます"),
            ("components/menu-item", "メニュー内の一つの命令、チェック項目、サブメニューへの入口です"),
            ("components/tooltip", "入力を奪わず、操作の補足を一時表示します"),
            ("components/popup", "ある部品を起点として一時的な操作領域を開きます"),
            ("components/dialog", "削除など、続ける前に回答が必要な操作に使います"),
            ("components/dialog-content", "見出し、本文、操作、閉じるボタンを分けて配置します"),
            ("components/toast", "保存完了など、返事が要らない結果を知らせます"),
            ("components/toast-host", "ToastController に追加した通知を画面に配置します"),
            ("components/web-view", "Web コンテンツをアプリの中に組み込みます"),
        ]),
    ];

    /// <summary>Writes section and category landing pages and their nested DocFX tables of contents.</summary>
    /// <param name="staging">DocFX input directory.</param>
    /// <param name="pages">Source-to-output route map.</param>
    /// <param name="titles">Source document titles.</param>
    public static void Write(string staging, IReadOnlyDictionary<string, string> pages, IReadOnlyDictionary<string, string> titles)
    {
        string rootToc = """
            - name: ホーム
              href: index.md
            - name: 利用ガイド
              href: guides/
            - name: サンプル
              href: samples/index.md
            - name: 開発
              href: development/index.md
            - name: 設計
              href: design/index.md
            """;
        File.WriteAllText(Path.Combine(staging, "toc.yml"), rootToc);
        var toc = new StringBuilder("- name: 利用ガイドの読み方\n  href: index.md\n");
        var index = new StringBuilder("\n## 機能から探す\n\n");
        IOrderedEnumerable<IGrouping<string, KeyValuePair<string, string>>> categories = pages.Where(p => p.Key.StartsWith("docs/features/", StringComparison.Ordinal))
            .GroupBy(p => p.Key.Split('/')[2], StringComparer.Ordinal)
            .OrderBy(g => CategoryOrder(g.Key)).ThenBy(g => g.Key, StringComparer.Ordinal);
        foreach (IGrouping<string, KeyValuePair<string, string>> category in categories)
        {
            string name = _categories.FirstOrDefault(c => c.Key == category.Key).Name ?? category.Key;
            string directory = Path.Combine(staging, "guides", category.Key);
            Directory.CreateDirectory(directory);
            toc.Append("- name: ").AppendLine(JsonSerializer.Serialize(name));
            toc.Append("  href: ").Append(category.Key).AppendLine("/");
            index.Append("- [").Append(name).Append("](").Append(category.Key).AppendLine("/index.md)");
            bool ui = category.Key == "ui";
            var landing = new StringBuilder("# " + name + "\n\n");
            landing.AppendLine(ui
                ? "初めての方はクイックスタートでボタンを押し、次に設定画面を作ってみましょう。各例は前のページのコードなしで試せます。"
                : "各ページの説明・C#の利用例・固有の注意点を確認できます。実行ボタンがある例はブラウザー内でも試せます。").AppendLine();
            if (ui)
            {
                landing.AppendLine("[クイックスタート](getting-started/index.md) ／ [仕組みを知る](overview/index.md) ／ [部品を探す](components/index.md) ／ [API](api/index.md) ／ [症状から調べる](troubleshooting/index.md)").AppendLine();
                landing.AppendLine("**作って学ぶ**　[設定画面](tutorial/index.md) → [商品管理アプリ](tutorial/products/index.md) → [ゲームメニュー](tutorial/game/index.md)").AppendLine();
            }

            var localToc = new StringBuilder("- name: この機能の目次\n  href: index.md\n");
            IEnumerable<TopicLink> topics = category.Where(p => !IsConsolidatedSignal(p.Key))
                .Select(p => new TopicLink(p.Value, titles[p.Key], Describe(p.Key, ui)));
            foreach (IGrouping<int, TopicLink> section in topics.GroupBy(p => p.Topic.Section).OrderBy(g => g.Key))
            {
                string sectionName = ui ? (section.Key < _uiSections.Length ? _uiSections[section.Key].Name : "その他のUI")
                    : section.Key switch { 0 => "概要・基本", 1 => "機能・使い方", _ => "実行環境・連携" };
                landing.Append("## ").AppendLine(sectionName).AppendLine();
                localToc.Append("- name: ").AppendLine(sectionName).AppendLine("  items:");
                foreach (TopicLink page in section.OrderBy(p => p.Topic.Order).ThenBy(p => p.Title, StringComparer.Ordinal).ThenBy(p => p.Value, StringComparer.Ordinal))
                {
                    string route = page.Value.Substring(("guides/" + category.Key + "/").Length).Replace(".html", ".md", StringComparison.Ordinal);
                    string title = ui && page.Title.StartsWith("UI：", StringComparison.Ordinal) ? page.Title.Substring(3) : page.Title;
                    landing.Append("- [").Append(title.Replace("[", "\\[", StringComparison.Ordinal).Replace("]", "\\]", StringComparison.Ordinal)).Append("](").Append(route).Append(')');
                    if (page.Topic.Task is string task)
                    {
                        landing.Append(" — ").Append(task);
                    }

                    landing.AppendLine();
                    string label = ui && route.StartsWith("components/", StringComparison.Ordinal) && title.EndsWith('）') && title.Contains('（')
                        ? title[(title.LastIndexOf('（') + 1)..^1]
                        : title;
                    localToc.Append("  - name: ").AppendLine(JsonSerializer.Serialize(label));
                    localToc.Append("    href: ").AppendLine(JsonSerializer.Serialize(route));
                }

                landing.AppendLine();
            }

            File.WriteAllText(Path.Combine(directory, "index.md"), landing.ToString());
            File.WriteAllText(Path.Combine(directory, "toc.yml"), localToc.ToString());
        }

        File.AppendAllText(Path.Combine(staging, "guides", "index.md"), index.ToString());
        File.WriteAllText(Path.Combine(staging, "guides", "toc.yml"), toc.ToString());
    }

    /// <summary>Retains old guide URLs with an accessible link and CSP-compatible client-side navigation.</summary>
    /// <param name="output">Generated HTML directory.</param>
    /// <param name="pages">Source-to-output route map.</param>
    public static void WriteLegacyPages(string output, IReadOnlyDictionary<string, string> pages)
    {
        File.WriteAllText(Path.Combine(output, "legacy-navigation.js"), "const target = document.querySelector('a[data-moved-to]'); if (target) location.replace(target.getAttribute('href') + location.search + location.hash);\n");
        foreach (KeyValuePair<string, string> page in pages.Where(p => p.Key.StartsWith("docs/features/", StringComparison.Ordinal)))
        {
            string oldRoute = page.Key.Substring("docs/".Length);
            if (oldRoute == "features/ui/functions.md")
            {
                oldRoute = "features/ui/function-components.md";
            }

            oldRoute = oldRoute.EndsWith("/README.md", StringComparison.Ordinal)
                ? oldRoute[..^"README.md".Length] + "index.html" : oldRoute[..^3] + "/index.html";
            string file = Path.Combine(output, oldRoute);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            string target = "/" + page.Value[..^"index.html".Length];
            string html = "<!doctype html><html lang=\"ja\"><meta charset=\"utf-8\"><title>ページの移転 | Lumyte Docs</title><link rel=\"canonical\" href=\"" + WebUtility.HtmlEncode(target)
                + "\"><main><h1>ページを移転しました</h1><p><a data-moved-to href=\"" + WebUtility.HtmlEncode(target)
                + "\">新しい利用ガイドへ</a></p></main><script src=\"/legacy-navigation.js\"></script></html>";
            File.WriteAllText(file, html);
        }
    }

    private static int CategoryOrder(string key)
    {
        int order = Array.FindIndex(_categories, c => c.Key == key);
        return order < 0 ? int.MaxValue : order;
    }

    private static bool IsConsolidatedSignal(string source) => source.StartsWith("docs/features/signals/", StringComparison.Ordinal)
        && Path.GetFileName(source) is "getting-started.md" or "values.md" or "computed.md" or "effects.md" or "batching.md";

    private static (int Section, int Order, string? Task) Describe(string source, bool ui)
    {
        if (!ui)
        {
            return (Section(source), source.EndsWith("/README.md", StringComparison.Ordinal) ? 0 : 1, null);
        }

        string page = source["docs/features/ui/".Length..^3];
        for (int section = 0; section < _uiSections.Length; section++)
        {
            (string Page, string Task)[] topics = _uiSections[section].Topics;
            int index = Array.FindIndex(topics, t => t.Page == page);
            if (index >= 0)
            {
                return (section, index, topics[index].Task);
            }
        }

        return (_uiSections.Length, 0, null);
    }

    private static int Section(string source) => Path.GetFileNameWithoutExtension(source) switch
    {
        "README" or "contracts" or "layout" or "functions" or "rendering" => 0,
        "browser" or "desktop" or "headless" or "native" or "direct3d12" or "openal" or "windows" or "fixture" or "remote" => 2,
        var name when name.EndsWith("-browser", StringComparison.Ordinal) || name.Contains("host", StringComparison.Ordinal) => 2,
        _ => 1,
    };

    private readonly record struct TopicLink(string Value, string Title, (int Section, int Order, string? Task) Topic);
}
