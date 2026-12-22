using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using Markdig;

namespace BimContour.Revit.Ui.Docs;

/// <summary>
///     Generates a static HTML site from a plugin's docs-for-user markdown folder: one page per
///     document, a sidebar with the whole tree, and an embedded stylesheet. Pure file work — no
///     Revit, no UI — so it is unit-testable.
/// </summary>
public sealed class DocsSiteGenerator
{
    private const string EntryPageName = "page-1.html";
    private const string NotFoundMessage = "Документация не найдена";

    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()
        .Build();

    /// <summary>
    ///     Generates the site into the output directory and returns the entry page path. The output
    ///     directory is wiped of previously generated pages, so a shrinking docs tree leaves no
    ///     stale pages behind.
    /// </summary>
    /// <param name="pluginTitle">The plugin name shown in the site header and page titles.</param>
    /// <param name="docsRoot">The directory holding the plugin's markdown documents.</param>
    /// <param name="outputDirectory">The directory receiving the generated HTML pages.</param>
    public string Generate(string pluginTitle, string docsRoot, string outputDirectory)
    {
        if (pluginTitle is null) throw new ArgumentNullException(nameof(pluginTitle));
        if (docsRoot is null) throw new ArgumentNullException(nameof(docsRoot));
        if (outputDirectory is null) throw new ArgumentNullException(nameof(outputDirectory));

        var nodes = new DocsCatalog().Build(docsRoot);
        var leaves = Leaves(nodes).ToList();

        Directory.CreateDirectory(outputDirectory);
        foreach (var stalePage in Directory.EnumerateFiles(outputDirectory, "*.html"))
            File.Delete(stalePage);

        var entryPage = Path.Combine(outputDirectory, EntryPageName);
        if (leaves.Count == 0)
        {
            File.WriteAllText(
                entryPage,
                Page(pluginTitle, NotFoundMessage, string.Empty,
                    "<p>Папка <code>docs-for-user</code> не найдена рядом с плагином.</p>"));
            return entryPage;
        }

        for (var index = 0; index < leaves.Count; index++)
        {
            var pagePath = Path.Combine(outputDirectory, $"page-{index + 1}.html");
            File.WriteAllText(pagePath, Page(pluginTitle, leaves[index].Name, Sidebar(nodes, index), RenderBody(leaves[index])));
        }

        return entryPage;
    }

    private static IEnumerable<DocsNode> Leaves(IEnumerable<DocsNode> nodes)
    {
        foreach (var node in nodes)
        {
            if (node.IsFolder)
            {
                foreach (var leaf in Leaves(node.Children))
                    yield return leaf;
            }
            else
            {
                yield return node;
            }
        }
    }

    private static string RenderBody(DocsNode document)
    {
        if (document.FilePath is null)
        {
            return string.Empty;
        }

        try
        {
            return Markdown.ToHtml(File.ReadAllText(document.FilePath), Pipeline);
        }
        catch (Exception exception)
        {
            return $"<p>Не удалось открыть документ.</p><pre>{Html(exception.Message)}</pre>";
        }
    }

    private static string Sidebar(IReadOnlyList<DocsNode> nodes, int activeIndex)
    {
        var items = new StringBuilder();
        var nextIndex = 0;
        AppendLevel(nodes, items, ref nextIndex, activeIndex);
        return items.ToString();
    }

    private static void AppendLevel(
        IReadOnlyList<DocsNode> nodes,
        StringBuilder items,
        ref int nextIndex,
        int activeIndex)
    {
        items.Append("<ul>");
        foreach (var node in nodes)
        {
            if (node.IsFolder)
            {
                items.Append("<li><span class=\"group\">").Append(Html(node.Name)).Append("</span><ul>");
                AppendLevel(node.Children, items, ref nextIndex, activeIndex);
                items.Append("</ul></li>");
                continue;
            }

            var pageIndex = nextIndex;
            nextIndex++;
            items.Append("<li><a href=\"page-").Append(pageIndex + 1).Append(".html\"");
            if (pageIndex == activeIndex)
                items.Append(" class=\"active\"");
            items.Append('>').Append(Html(node.Name)).Append("</a></li>");
        }

        items.Append("</ul>");
    }

    private static string Page(string pluginTitle, string pageTitle, string sidebar, string body)
    {
        var fullTitle = $"{Html(pageTitle)} — {Html(pluginTitle)}";
        return $"""
                <!DOCTYPE html>
                <html lang="ru">
                <head>
                <meta charset="utf-8">
                <meta name="viewport" content="width=device-width, initial-scale=1">
                <title>{fullTitle}</title>
                <style>{Css}</style>
                </head>
                <body>
                <aside class="sidebar">
                <div class="brand">{Html(pluginTitle)}</div>
                <nav>{sidebar}</nav>
                <div class="footer">BimContour</div>
                </aside>
                <main class="content">{body}</main>
                </body>
                </html>
                """;
    }

    private static string Html(string text) => WebUtility.HtmlEncode(text);

    private const string Css = """
        :root {
            --bg: #f6f7f9;
            --panel: #ffffff;
            --text: #1f2328;
            --muted: #667085;
            --border: #d8dee4;
            --accent: #0969da;
            --accent-soft: #ddf4ff;
            --code-bg: #f0f1f3;
            --table-head: #f0f1f3;
            --zebra: rgba(31, 35, 40, 0.04);
            --hover: #eceff2;
        }

        @media (prefers-color-scheme: dark) {
            :root {
                --bg: #16181d;
                --panel: #1f2328;
                --text: #e6e8eb;
                --muted: #8b949e;
                --border: #3a4048;
                --accent: #58a6ff;
                --accent-soft: rgba(88, 166, 255, 0.12);
                --code-bg: #2a2f36;
                --table-head: #262b32;
                --zebra: rgba(255, 255, 255, 0.04);
                --hover: #2a2f36;
            }
        }

        * { box-sizing: border-box; }

        body {
            margin: 0;
            min-height: 100vh;
            display: flex;
            background: var(--bg);
            color: var(--text);
            font-family: "Segoe UI", system-ui, -apple-system, "Helvetica Neue", Arial, sans-serif;
            font-size: 15px;
            line-height: 1.6;
        }

        .sidebar {
            flex: 0 0 280px;
            display: flex;
            flex-direction: column;
            height: 100vh;
            position: sticky;
            top: 0;
            background: var(--panel);
            border-right: 1px solid var(--border);
        }

        .brand {
            padding: 20px 20px 14px;
            font-size: 16px;
            font-weight: 600;
        }

        .sidebar nav {
            flex: 1;
            overflow-y: auto;
            padding: 0 12px 12px;
        }

        .sidebar ul {
            margin: 0;
            padding: 0;
            list-style: none;
        }

        .sidebar li a {
            display: block;
            padding: 6px 12px;
            border-radius: 6px;
            color: var(--muted);
            text-decoration: none;
            font-size: 14px;
        }

        .sidebar li a:hover {
            background: var(--hover);
            color: var(--text);
        }

        .sidebar li a.active {
            background: var(--accent-soft);
            color: var(--accent);
            font-weight: 600;
        }

        .group {
            display: block;
            padding: 14px 12px 4px;
            font-size: 12px;
            font-weight: 700;
            letter-spacing: 0.04em;
            text-transform: uppercase;
            color: var(--muted);
        }

        .footer {
            padding: 14px 20px;
            border-top: 1px solid var(--border);
            font-size: 12px;
            color: var(--muted);
        }

        .content {
            flex: 1;
            min-width: 0;
            max-width: 920px;
            padding: 40px 48px 64px;
        }

        h1 {
            margin: 0 0 16px;
            padding-bottom: 12px;
            border-bottom: 1px solid var(--border);
            font-size: 28px;
            line-height: 1.3;
        }

        h2 {
            margin: 32px 0 12px;
            padding-bottom: 8px;
            border-bottom: 1px solid var(--border);
            font-size: 21px;
            line-height: 1.35;
        }

        h3 {
            margin: 24px 0 8px;
            font-size: 17px;
        }

        h4 { margin: 18px 0 6px; font-size: 15px; }

        p { margin: 10px 0; }

        a { color: var(--accent); }

        strong { font-weight: 600; }

        ul, ol {
            margin: 10px 0;
            padding-left: 24px;
        }

        li { margin: 4px 0; }

        code {
            padding: 2px 6px;
            border-radius: 4px;
            background: var(--code-bg);
            font-family: Consolas, "Cascadia Mono", "SF Mono", monospace;
            font-size: 13px;
        }

        pre {
            margin: 14px 0;
            padding: 14px 16px;
            border-radius: 8px;
            background: var(--code-bg);
            overflow-x: auto;
        }

        pre code {
            padding: 0;
            background: none;
            font-size: 13px;
            line-height: 1.55;
        }

        table {
            width: 100%;
            margin: 16px 0;
            border-collapse: collapse;
            font-size: 14px;
        }

        th, td {
            padding: 8px 12px;
            border: 1px solid var(--border);
            text-align: left;
            vertical-align: top;
        }

        th {
            background: var(--table-head);
            font-weight: 600;
        }

        tbody tr:nth-child(even) { background: var(--zebra); }

        blockquote {
            margin: 14px 0;
            padding: 2px 16px;
            border-left: 4px solid var(--accent);
            color: var(--muted);
        }

        img {
            max-width: 100%;
            border-radius: 8px;
        }

        hr {
            margin: 24px 0;
            border: none;
            border-top: 1px solid var(--border);
        }
        """;
}
