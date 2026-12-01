using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;

namespace SiteConstructor.Web.Site;

/// <summary>
/// Упрощённая разметка текстов (вместо HTML, чтобы редактор не мог сломать вёрстку или вставить скрипт):
/// <list type="bullet">
/// <item>пустая строка — новый абзац; «## » и «### » — подзаголовки; «- » — список; «1. » — нумерованный; «&gt; » — врезка;</item>
/// <item>**жирный**, *курсив*, [текст ссылки](адрес).</item>
/// </list>
/// Весь текст сначала экранируется, поэтому теги из ввода выводятся как текст.
/// </summary>
public static partial class MiniMarkup
{
    [GeneratedRegex(@"\[([^\]\n]+)\]\(([^)\s]+)\)")]
    private static partial Regex LinkPattern();

    [GeneratedRegex(@"\*\*(.+?)\*\*")]
    private static partial Regex BoldPattern();

    [GeneratedRegex(@"(?<![\*\w])\*(?!\s)(.+?)(?<!\s)\*(?!\*)")]
    private static partial Regex ItalicPattern();

    [GeneratedRegex(@"^\d+[.)]\s+")]
    private static partial Regex OrderedPattern();

    /// <summary>Разрешённые адреса ссылок: относительные (/…, #…), http(s), mailto, tel. Остальное (javascript: и т. п.) — «#».</summary>
    public static string SafeUrl(string? url)
    {
        url = url?.Trim() ?? "";
        if (url.Length == 0) return "#";
        if (url.StartsWith('/') && !url.StartsWith("//")) return url;
        if (url.StartsWith('#') || url.StartsWith('?')) return url;
        if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || url.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) || url.StartsWith("tel:", StringComparison.OrdinalIgnoreCase))
            return url;
        return "#";
    }

    public static bool IsExternal(string? url) =>
        url is not null && (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase));

    /// <summary>Строчная разметка: жирный, курсив, ссылки. Вход — сырой текст.</summary>
    public static string Inline(string? text)
    {
        var html = WebUtility.HtmlEncode(text ?? "");
        html = LinkPattern().Replace(html, m =>
        {
            var url = SafeUrl(WebUtility.HtmlDecode(m.Groups[2].Value));
            var ext = IsExternal(url) ? " target=\"_blank\" rel=\"noopener\"" : "";
            return $"<a href=\"{WebUtility.HtmlEncode(url)}\"{ext}>{m.Groups[1].Value}</a>";
        });
        html = BoldPattern().Replace(html, "<strong>$1</strong>");
        html = ItalicPattern().Replace(html, "<em>$1</em>");
        return html;
    }

    /// <summary>Заголовок: часть в *звёздочках* — акцент (курсив цветом темы).</summary>
    public static MarkupString Heading(string? text)
    {
        var html = WebUtility.HtmlEncode(text ?? "");
        html = ItalicPattern().Replace(html, "<em class=\"accent\">$1</em>");
        return new MarkupString(html);
    }

    /// <summary>Заголовок без разметки (для title, alt, поиска).</summary>
    public static string Plain(string? text) => (text ?? "").Replace("*", "");

    public static MarkupString ToMarkup(string? text) => new(ToHtml(text));

    public static string ToHtml(string? text)
    {
        var lines = (text ?? "").Replace("\r\n", "\n").Split('\n');
        var sb = new StringBuilder();
        var para = new List<string>();
        string? listTag = null;

        void FlushPara()
        {
            if (para.Count == 0) return;
            sb.Append("<p>").Append(string.Join("<br>", para.Select(Inline))).Append("</p>");
            para.Clear();
        }
        void CloseList()
        {
            if (listTag is null) return;
            sb.Append("</").Append(listTag).Append('>');
            listTag = null;
        }
        void OpenList(string tag)
        {
            if (listTag == tag) return;
            CloseList();
            sb.Append('<').Append(tag).Append('>');
            listTag = tag;
        }

        foreach (var raw in lines)
        {
            var line = raw.TrimEnd();
            if (line.Length == 0)
            {
                FlushPara();
                CloseList();
                continue;
            }
            if (line.StartsWith("### "))
            {
                FlushPara(); CloseList();
                sb.Append("<h3>").Append(Inline(line[4..])).Append("</h3>");
            }
            else if (line.StartsWith("## "))
            {
                FlushPara(); CloseList();
                sb.Append("<h2>").Append(Inline(line[3..])).Append("</h2>");
            }
            else if (line.StartsWith("> "))
            {
                FlushPara(); CloseList();
                sb.Append("<blockquote>").Append(Inline(line[2..])).Append("</blockquote>");
            }
            else if (line.StartsWith("- ") || line.StartsWith("• "))
            {
                FlushPara();
                OpenList("ul");
                sb.Append("<li>").Append(Inline(line[2..])).Append("</li>");
            }
            else if (OrderedPattern().Match(line) is { Success: true } m)
            {
                FlushPara();
                OpenList("ol");
                sb.Append("<li>").Append(Inline(line[m.Length..])).Append("</li>");
            }
            else
            {
                CloseList();
                para.Add(line);
            }
        }
        FlushPara();
        CloseList();
        return sb.ToString();
    }
}
