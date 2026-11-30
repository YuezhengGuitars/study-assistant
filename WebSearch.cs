using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace QiuZhenPlanner;

public sealed class WebResult
{
    public string Title { get; set; } = "";
    public string Url { get; set; } = "";
    public string Snippet { get; set; } = "";
}

public static class WebSearch
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(18) };

    static WebSearch()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/122.0 Safari/537.36");
        Http.DefaultRequestHeaders.AcceptLanguage.ParseAdd("zh-CN,zh;q=0.9,en;q=0.8");
    }

    public static async Task<List<WebResult>> SearchAsync(string query, int count = 6)
    {
        query = (query ?? "").Trim();
        if (query.Length == 0) return new List<WebResult>();
        if (query.Length > 200) query = query[..200];

        var results = await TryBing(query, count);
        if (results.Count == 0) results = await TryDuckDuckGo(query, count);
        return results;
    }

    private static async Task<List<WebResult>> TryBing(string query, int count)
    {
        var list = new List<WebResult>();
        try
        {
            string url = "https://www.bing.com/search?q=" + Uri.EscapeDataString(query) + "&setlang=zh-Hans&count=10";
            string html = await Http.GetStringAsync(url).ConfigureAwait(false);
            foreach (Match block in Regex.Matches(html, "<li class=\"b_algo\".*?</li>", RegexOptions.Singleline))
            {
                var a = Regex.Match(block.Value, "<h2[^>]*>\\s*<a[^>]*href=\"([^\"]+)\"[^>]*>(.*?)</a>", RegexOptions.Singleline);
                if (!a.Success) continue;
                string href = WebUtility.HtmlDecode(a.Groups[1].Value);
                if (!href.StartsWith("http")) continue;
                string title = Clean(a.Groups[2].Value);
                var p = Regex.Match(block.Value, "<p[^>]*>(.*?)</p>", RegexOptions.Singleline);
                string snippet = p.Success ? Clean(p.Groups[1].Value) : "";
                if (title.Length == 0) continue;
                list.Add(new WebResult { Title = title, Url = href, Snippet = snippet });
                if (list.Count >= count) break;
            }
        }
        catch
        {
        }
        return list;
    }

    private static async Task<List<WebResult>> TryDuckDuckGo(string query, int count)
    {
        var list = new List<WebResult>();
        try
        {
            string url = "https://html.duckduckgo.com/html/?q=" + Uri.EscapeDataString(query);
            string html = await Http.GetStringAsync(url).ConfigureAwait(false);
            var links = Regex.Matches(html, "<a[^>]*class=\"result__a\"[^>]*href=\"([^\"]+)\"[^>]*>(.*?)</a>", RegexOptions.Singleline);
            var snippets = Regex.Matches(html, "<a[^>]*class=\"result__snippet\"[^>]*>(.*?)</a>", RegexOptions.Singleline);
            for (int i = 0; i < links.Count && list.Count < count; i++)
            {
                string href = WebUtility.HtmlDecode(links[i].Groups[1].Value);
                if (href.Contains("uddg="))
                {
                    var m = Regex.Match(href, "uddg=([^&]+)");
                    if (m.Success) href = Uri.UnescapeDataString(m.Groups[1].Value);
                }
                if (!href.StartsWith("http")) continue;
                string title = Clean(links[i].Groups[2].Value);
                string snippet = i < snippets.Count ? Clean(snippets[i].Groups[1].Value) : "";
                if (title.Length == 0) continue;
                list.Add(new WebResult { Title = title, Url = href, Snippet = snippet });
            }
        }
        catch
        {
        }
        return list;
    }

    public static string ExtractFirstUrl(string text)
    {
        var m = Regex.Match(text ?? "", "https?://[^\\s<>\"'）)，。]+");
        return m.Success ? m.Value : null;
    }

    public static async Task<string> FetchAsync(string url)
    {
        try
        {
            string html = await Http.GetStringAsync(url).ConfigureAwait(false);
            html = Regex.Replace(html, "<script.*?</script>", "", RegexOptions.Singleline | RegexOptions.IgnoreCase);
            html = Regex.Replace(html, "<style.*?</style>", "", RegexOptions.Singleline | RegexOptions.IgnoreCase);
            string text = Clean(html);
            if (text.Length > 6000) text = text[..6000];
            return text;
        }
        catch (Exception ex)
        {
            return "（抓取网页失败：" + ex.Message + "）";
        }
    }

    public static string FormatResults(List<WebResult> results)
    {
        if (results.Count == 0) return "";
        var sb = new System.Text.StringBuilder();
        int i = 1;
        foreach (var r in results)
        {
            sb.AppendLine($"[{i}] {r.Title}");
            sb.AppendLine("URL: " + r.Url);
            if (!string.IsNullOrWhiteSpace(r.Snippet)) sb.AppendLine("摘要: " + r.Snippet);
            sb.AppendLine();
            i++;
        }
        return sb.ToString();
    }

    private static string Clean(string html)
    {
        if (string.IsNullOrEmpty(html)) return "";
        string text = Regex.Replace(html, "<[^>]+>", " ");
        text = WebUtility.HtmlDecode(text);
        text = Regex.Replace(text, @"\s+", " ").Trim();
        return text;
    }
}
