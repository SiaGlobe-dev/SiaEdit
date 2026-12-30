/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace SiaEdit;

/// <summary>
/// Простой рендер Markdown в красивую HTML-страницу для панели «Просмотр».
/// Без внешних пакетов: заголовки, абзацы, списки, цитаты, таблицы, код,
/// жирный/курсив, ссылки и картинки. Тема светлая, «бумажная» — читать удобно.
/// </summary>
public static partial class MarkdownPreview
{
    /// <summary>Собрать полную HTML-страницу из текста Markdown.</summary>
    public static string ToHtml(string markdown, string title)
    {
        var body = Render(markdown ?? string.Empty);

        return "<!doctype html><html lang=\"ru\"><head><meta charset=\"utf-8\">" +
               "<title>" + Escape(title) + "</title><style>" + Css + "</style></head>" +
               "<body><article class=\"md\">" + body + "</article></body></html>";
    }

    private const string Css = """
        html, body { margin: 0; padding: 0; background: #ffffff; }
        body {
          font-family: "Segoe UI", Arial, sans-serif;
          font-size: 16px;
          line-height: 1.66;
          color: #1f2937;
        }
        .md { max-width: 900px; margin: 0 auto; padding: 26px 28px 60px; }
        .md > :first-child { margin-top: 0; }
        h1, h2, h3, h4, h5, h6 {
          line-height: 1.25;
          margin: 1.5em 0 0.6em;
          color: #0f172a;
          font-weight: 700;
        }
        h1 { font-size: 30px; border-bottom: 2px solid #e5e9f2; padding-bottom: 10px; }
        h2 { font-size: 24px; border-bottom: 1px solid #eef1f7; padding-bottom: 8px; }
        h3 { font-size: 20px; }
        h4 { font-size: 18px; }
        h5, h6 { font-size: 16px; color: #334155; }
        p { margin: 0.75em 0; }
        a { color: #1a56db; text-decoration: none; }
        a:hover { text-decoration: underline; }
        strong { color: #0f172a; }
        code {
          font-family: "Cascadia Mono", Consolas, "Courier New", monospace;
          font-size: 14px;
          background: #f3f5fa;
          border: 1px solid #e3e8f2;
          border-radius: 6px;
          padding: 1px 6px;
        }
        pre {
          background: #f7f9fc;
          border: 1px solid #e3e8f2;
          border-radius: 10px;
          padding: 14px 16px;
          overflow-x: auto;
        }
        pre code { background: none; border: 0; padding: 0; font-size: 14px; }
        blockquote {
          margin: 1em 0;
          padding: 8px 16px;
          border-left: 4px solid #1a56db;
          background: #f5f8ff;
          color: #334155;
          border-radius: 0 8px 8px 0;
        }
        ul, ol { margin: 0.7em 0; padding-left: 26px; }
        li { margin: 0.25em 0; }
        hr { border: 0; border-top: 1px solid #e5e9f2; margin: 2em 0; }
        table { border-collapse: collapse; margin: 1em 0; width: 100%; font-size: 15px; }
        th, td { border: 1px solid #e3e8f2; padding: 8px 10px; text-align: left; }
        th { background: #f5f8ff; font-weight: 700; }
        tr:nth-child(even) td { background: #fbfcfe; }
        img { max-width: 100%; border-radius: 8px; }
        .task { list-style: none; margin-left: -20px; }
        .task input { margin-right: 8px; }
        """;

    private static string Render(string markdown)
    {
        // Служебные HTML-комментарии (штампы документов) на странице не показываем.
        markdown = Regex.Replace(markdown, "<!--.*?-->", string.Empty, RegexOptions.Singleline);

        var lines = markdown.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var html = new StringBuilder();
        var i = 0;
        var paragraph = new List<string>();

        void FlushParagraph()
        {
            if (paragraph.Count == 0)
            {
                return;
            }

            var text = string.Join("\n", paragraph).Trim();
            paragraph.Clear();
            if (text.Length > 0)
            {
                html.Append("<p>").Append(Inline(text)).Append("</p>\n");
            }
        }

        while (i < lines.Length)
        {
            var line = lines[i];
            var trimmed = line.Trim();

            // Пустая строка — граница абзаца.
            if (trimmed.Length == 0)
            {
                FlushParagraph();
                i++;
                continue;
            }

            // Код в тройных кавычках.
            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                FlushParagraph();
                var language = trimmed.Length > 3 ? trimmed[3..].Trim() : string.Empty;
                i++;
                var code = new StringBuilder();
                while (i < lines.Length && !lines[i].Trim().StartsWith("```", StringComparison.Ordinal))
                {
                    code.Append(lines[i]).Append('\n');
                    i++;
                }

                i++; // закрывающая ``` (или конец файла)
                html.Append("<pre><code data-lang=\"").Append(Escape(language)).Append("\">")
                    .Append(Escape(code.ToString())).Append("</code></pre>\n");
                continue;
            }

            // Заголовки.
            var heading = Regex.Match(trimmed, @"^(#{1,6})\s+(.*)$");
            if (heading.Success)
            {
                FlushParagraph();
                var level = heading.Groups[1].Length;
                html.Append("<h").Append(level).Append('>')
                    .Append(Inline(heading.Groups[2].Value.Trim().TrimEnd('#').Trim()))
                    .Append("</h").Append(level).Append(">\n");
                i++;
                continue;
            }

            // Горизонтальная линия.
            if (Regex.IsMatch(trimmed, @"^(\*\s*){3,}$|^(-\s*){3,}$|^(_\s*){3,}$"))
            {
                FlushParagraph();
                html.Append("<hr>\n");
                i++;
                continue;
            }

            // Цитата.
            if (trimmed.StartsWith('>'))
            {
                FlushParagraph();
                var quote = new StringBuilder();
                while (i < lines.Length && lines[i].Trim().StartsWith('>'))
                {
                    var piece = lines[i].Trim();
                    quote.Append(piece.Length > 1 ? piece[1..].TrimStart() : string.Empty).Append('\n');
                    i++;
                }

                html.Append("<blockquote>").Append(Inline(quote.ToString().TrimEnd())).Append("</blockquote>\n");
                continue;
            }

            // Таблица: строка с | и следующая — разделитель |---|.
            if (trimmed.StartsWith('|') && i + 1 < lines.Length &&
                Regex.IsMatch(lines[i + 1].Trim(), @"^\|?[\s:\-|]+\|?$") &&
                lines[i + 1].Contains('-'))
            {
                FlushParagraph();
                html.Append(RenderTable(lines, ref i));
                continue;
            }

            // Списки (маркеры и нумерация).
            if (Regex.IsMatch(trimmed, @"^[-*+]\s+") || Regex.IsMatch(trimmed, @"^\d+[.)]\s+"))
            {
                FlushParagraph();
                html.Append(RenderList(lines, ref i));
                continue;
            }

            paragraph.Add(line);
            i++;
        }

        FlushParagraph();
        return html.ToString();
    }

    private static string RenderTable(string[] lines, ref int index)
    {
        var header = SplitRow(lines[index]);
        index += 2; // шапка и разделитель

        var body = new List<string[]>();
        while (index < lines.Length && lines[index].Trim().StartsWith('|'))
        {
            body.Add(SplitRow(lines[index]));
            index++;
        }

        var html = new StringBuilder("<table><thead><tr>");
        foreach (var cell in header)
        {
            html.Append("<th>").Append(Inline(cell)).Append("</th>");
        }

        html.Append("</tr></thead><tbody>");
        foreach (var row in body)
        {
            html.Append("<tr>");
            for (var c = 0; c < header.Length; c++)
            {
                html.Append("<td>").Append(Inline(c < row.Length ? row[c] : string.Empty)).Append("</td>");
            }

            html.Append("</tr>");
        }

        html.Append("</tbody></table>\n");
        return html.ToString();
    }

    private static string[] SplitRow(string line)
    {
        var trimmed = line.Trim().Trim('|');
        return Array.ConvertAll(trimmed.Split('|'), part => part.Trim());
    }

    private static string RenderList(string[] lines, ref int index)
    {
        var first = lines[index].Trim();
        var ordered = Regex.IsMatch(first, @"^\d+[.)]\s+");
        var html = new StringBuilder(ordered ? "<ol>\n" : "<ul>\n");

        while (index < lines.Length)
        {
            var trimmed = lines[index].Trim();
            var isItem = Regex.IsMatch(trimmed, @"^[-*+]\s+") || Regex.IsMatch(trimmed, @"^\d+[.)]\s+");

            if (isItem)
            {
                var text = Regex.Replace(trimmed, @"^([-*+]|\d+[.)])\s+", string.Empty);
                index++;

                // Продолжение пункта: следующие строки без нового маркера — та же мысль.
                while (index < lines.Length)
                {
                    var next = lines[index].Trim();
                    if (next.Length == 0 ||
                        Regex.IsMatch(next, @"^[-*+]\s+") ||
                        Regex.IsMatch(next, @"^\d+[.)]\s+") ||
                        next.StartsWith('#') ||
                        next.StartsWith('>') ||
                        next.StartsWith('|') ||
                        next.StartsWith("```", StringComparison.Ordinal))
                    {
                        break;
                    }

                    text += " " + next;
                    index++;
                }

                html.Append("<li>").Append(Inline(text)).Append("</li>\n");
                continue;
            }

            // Пустая строка внутри списка — не конец, если дальше снова пункт.
            if (trimmed.Length == 0)
            {
                var look = index + 1;
                while (look < lines.Length && lines[look].Trim().Length == 0)
                {
                    look++;
                }

                if (look < lines.Length &&
                    (Regex.IsMatch(lines[look].Trim(), @"^[-*+]\s+") ||
                     Regex.IsMatch(lines[look].Trim(), @"^\d+[.)]\s+")))
                {
                    index = look;
                    continue;
                }
            }

            break;
        }

        html.Append(ordered ? "</ol>\n" : "</ul>\n");
        return html.ToString();
    }

    private static string Inline(string text)
    {
        var s = Escape(text);

        // Код — до остальных правил, чтобы внутри не срабатывали звёздочки.
        s = Regex.Replace(s, "`([^`]+)`", m => "<code>" + m.Groups[1].Value + "</code>");
        s = Regex.Replace(s, @"!\[([^\]]*)\]\(([^)\s]+)\)", m =>
            "<img alt=\"" + m.Groups[1].Value + "\" src=\"" + m.Groups[2].Value + "\">");
        s = Regex.Replace(s, @"\[([^\]]+)\]\(([^)\s]+)\)", m =>
            "<a href=\"" + m.Groups[2].Value + "\">" + m.Groups[1].Value + "</a>");
        s = Regex.Replace(s, @"\*\*([^*]+)\*\*", "<strong>$1</strong>");
        s = Regex.Replace(s, @"__([^_]+)__", "<strong>$1</strong>");
        s = Regex.Replace(s, @"\*([^*\n]+)\*", "<em>$1</em>");
        s = Regex.Replace(s, @"(?<![\w_])_([^_\n]+)_(?![\w_])", "<em>$1</em>");
        s = Regex.Replace(s, @"~~([^~]+)~~", "<del>$1</del>");

        // Переносы строк внутри абзаца — как обычный пробел, кроме двойного пробела в конце.
        s = Regex.Replace(s, @" {2,}\n", "<br>");
        s = s.Replace("\n", " ");
        return s;
    }

    private static string Escape(string text) => WebUtility.HtmlEncode(text ?? string.Empty);
}
