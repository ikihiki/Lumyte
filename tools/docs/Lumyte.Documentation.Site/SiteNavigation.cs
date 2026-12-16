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
            ("getting-started", "ボタンを押して色を変える"),
            ("layout", "余白を取り、部品を並べる"),
            ("functions", "状態を持つ部品を再利用する"),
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
        ("アプリを動かす", [
            ("application-browser", "標準ホストでブラウザーアプリを起動する"),
            ("desktop", "デスクトップで起動する"),
            ("headless", "描画せずにクリック数と幅を確かめる"),
            ("browser", "ブラウザーの入力と描画を自分でつなぐ"),
            ("rendering", "ネイティブの描画ループに組み込む"),
            ("webview-cef", "CEFでWebページを埋め込む"),
        ]),
        ("実装資料・診断", [
            ("automation-host", "自動操作を実行する"),
            ("capture-diagnostics", "描画診断を受け取る"),
            ("contracts", "ホストが共有する型を調べる"),
            ("webview", "準備前の要求がいつ送られるか確認する"),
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
                ? "最初の3ページでは、ボタンを作り、並べ、繰り返し使える部品にします。途中から読む場合は、作りたい画面に近い項目を選んでください。各例は前のページのコードなしで試せます。"
                : "各ページの説明・C#の利用例・固有の注意点を確認できます。実行ボタンがある例はブラウザー内でも試せます。").AppendLine();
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
                    localToc.Append("  - name: ").AppendLine(JsonSerializer.Serialize(title));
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
