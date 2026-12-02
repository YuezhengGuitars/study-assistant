using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UglyToad.PdfPig;

namespace QiuZhenPlanner;

public sealed class PdfDigest
{
    public string Path { get; set; } = "";
    public string FileName { get; set; } = "";
    public string Title { get; set; } = "";
    public string Author { get; set; } = "";
    public int Pages { get; set; }
    public List<string> Toc { get; } = new();
    public string Text { get; set; } = "";
    public string Samples { get; set; } = "";

    public string DisplayName => string.IsNullOrWhiteSpace(Title) ? System.IO.Path.GetFileNameWithoutExtension(FileName) : Title.Trim();
}

public static class PdfService
{
    private static readonly object CacheLock = new();
    private static readonly Dictionary<string, (DateTime Modified, long Length, PdfDigest Digest)> Cache = new();

    public static PdfDigest ExtractCached(string path)
    {
        lock (CacheLock)
        {
            try
            {
                var info = new FileInfo(path);
                if (Cache.TryGetValue(path, out var cached) &&
                    cached.Modified == info.LastWriteTimeUtc && cached.Length == info.Length)
                    return cached.Digest;
            }
            catch
            {
            }
        }

        var digest = Extract(path);
        lock (CacheLock)
        {
            try
            {
                var info = new FileInfo(path);
                Cache[path] = (info.LastWriteTimeUtc, info.Length, digest);
            }
            catch
            {
            }
        }
        return digest;
    }

    /// <summary>给 AI 的书库 PDF 资料：目录 + 开头正文，控制在 maxChars 内。</summary>
    public static string LibraryContext(AppState st, int maxChars = 9000)
    {
        var sb = new StringBuilder();
        foreach (var book in st.ActiveBooks)
        {
            if (string.IsNullOrWhiteSpace(book.PdfPath) || !File.Exists(book.PdfPath)) continue;
            try
            {
                var d = ExtractCached(book.PdfPath);
                sb.AppendLine($"=== 《{book.Name}》 ↔ {Path.GetFileName(book.PdfPath)}（{d.Pages} 页）===");
                var chapters = ChapterLines(d, 28);
                if (chapters.Count > 0)
                {
                    sb.AppendLine("目录（章节级）：");
                    foreach (var c in chapters) sb.AppendLine("- " + c);
                }
                if (!string.IsNullOrWhiteSpace(d.Text))
                {
                    string excerpt = d.Text.Replace("\r", "").Trim();
                    if (excerpt.Length > 1100) excerpt = excerpt[..1100];
                    sb.AppendLine("开头正文摘录：");
                    sb.AppendLine(excerpt);
                }
                if (!string.IsNullOrWhiteSpace(d.Samples))
                {
                    string samples = d.Samples.Replace("\r", "").Trim();
                    if (samples.Length > 1400) samples = samples[..1400];
                    sb.AppendLine("书中抽样页：");
                    sb.AppendLine(samples);
                }
                sb.AppendLine();
                if (sb.Length >= maxChars) break;
            }
            catch
            {
                // 单个 PDF 读取失败不影响其他书
            }
        }

        string text = sb.ToString().Trim();
        if (text.Length > maxChars) text = text[..maxChars] + "\n……";
        return text;
    }

    public static PdfDigest Extract(string path)
    {
        var digest = new PdfDigest
        {
            Path = path,
            FileName = Path.GetFileName(path)
        };

        using var document = PdfDocument.Open(path);
        digest.Pages = document.NumberOfPages;

        try
        {
            var info = document.Information;
            if (info != null)
            {
                digest.Title = info.Title ?? "";
                digest.Author = info.Author ?? "";
            }
        }
        catch
        {
        }

        try
        {
            if (document.TryGetBookmarks(out var bookmarks))
            {
                foreach (var node in bookmarks.GetNodes())
                {
                    string title = (node.Title ?? "").Trim();
                    if (title.Length == 0) continue;
                    if (digest.Toc.Count >= 600) break;
                    int indent = Math.Min(4, Math.Max(0, node.Level - 1));
                    digest.Toc.Add(new string(' ', indent * 2) + title);
                }
            }
        }
        catch
        {
        }

        // 抽前几页文字，给 AI 判断书的主题与难度
        try
        {
            var sb = new StringBuilder();
            int take = Math.Min(6, digest.Pages);
            for (int i = 1; i <= take; i++)
            {
                try
                {
                    sb.AppendLine(document.GetPage(i).Text);
                }
                catch
                {
                }
                if (sb.Length > 6000) break;
            }
            string text = sb.ToString().Replace("\r", "").Trim();
            if (text.Length > 6000) text = text[..6000];
            digest.Text = text;
        }
        catch
        {
        }

        // 抽样页：让 AI 看到书中段的真实内容，而不只是封面/前言
        try
        {
            var sb = new StringBuilder();
            int[] percents = { 25, 50, 75, 90 };
            foreach (int pct in percents)
            {
                int page = Math.Clamp(digest.Pages * pct / 100, 2, Math.Max(2, digest.Pages));
                try
                {
                    string text = document.GetPage(page).Text.Replace("\r", "").Trim();
                    if (text.Length == 0) continue;
                    if (text.Length > 900) text = text[..900];
                    sb.AppendLine($"--- 约第 {page} 页 ---");
                    sb.AppendLine(text);
                    if (sb.Length > 4000) break;
                }
                catch
                {
                }
            }
            digest.Samples = sb.ToString().Trim();
        }
        catch
        {
        }

        return digest;
    }

    /// <summary>挑一层“章节级”目录：优先 8–45 条的那一级，避免把几百个小节全塞给模型。</summary>
    public static List<string> ChapterLines(PdfDigest d, int max = 45)
    {
        if (d.Toc.Count == 0) return new List<string>();

        var groups = d.Toc
            .GroupBy(t => t.TakeWhile(c => c == ' ').Count())
            .OrderBy(g => g.Key)
            .ToList();

        var chosen = groups.FirstOrDefault(g => g.Count() >= 8 && g.Count() <= 45)
                     ?? groups.FirstOrDefault(g => g.Count() >= 5)
                     ?? groups.OrderByDescending(g => g.Count()).First();

        var lines = chosen.Select(t => t.Trim()).Where(t => t.Length > 0).Take(max).ToList();
        if (lines.Count < 3)
        {
            // 目录层级太粗（例如只有“上册/下册”），退回全目录
            lines = d.Toc.Select(t => t.Trim()).Where(t => t.Length > 0).Take(max).ToList();
        }
        return lines;
    }

    public static string Describe(PdfDigest d, int maxChars = 4500)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"=== {d.FileName} ===");
        sb.AppendLine($"页数：{d.Pages}；标题：{(string.IsNullOrWhiteSpace(d.Title) ? "（无）" : d.Title)}；作者：{(string.IsNullOrWhiteSpace(d.Author) ? "（无）" : d.Author)}");
        var chapters = ChapterLines(d, 45);
        if (chapters.Count > 0)
        {
            sb.AppendLine("目录/书签（章节级）：");
            foreach (var t in chapters) sb.AppendLine(t);
        }
        if (!string.IsNullOrWhiteSpace(d.Text))
        {
            sb.AppendLine("正文摘录：");
            string text = d.Text;
            if (text.Length > maxChars) text = text[..maxChars];
            sb.AppendLine(text);
        }
        if (!string.IsNullOrWhiteSpace(d.Samples))
        {
            sb.AppendLine("书中抽样页：");
            string samples = d.Samples;
            if (samples.Length > 1800) samples = samples[..1800];
            sb.AppendLine(samples);
        }
        return sb.ToString();
    }

    public static List<BookSubject> LocalFallback(IEnumerable<PdfDigest> digests)
    {
        var books = new List<BookSubject>();
        string[] colors = { "#2F6BFF", "#7C4DFF", "#F59E0B", "#10B981", "#EC4899", "#0EA5A5" };
        int idx = 0;
        foreach (var d in digests)
        {
            var book = new BookSubject
            {
                Id = Guid.NewGuid().ToString("N")[..8],
                Name = d.DisplayName,
                Color = colors[idx++ % colors.Length],
                Weight = 0.3,
                Enabled = true,
                SourcePdf = d.FileName,
                PdfPath = d.Path
            };

            var chapters = ChapterLines(d, 40);
            foreach (string t in chapters)
            {
                book.Units.Add(new BookUnit { Title = t, Detail = $"来自《{d.FileName}》目录", Phase = -1 });
            }

            if (book.Units.Count < 3)
            {
                book.Units.Clear();
                int chunk = Math.Max(30, (int)Math.Ceiling(d.Pages / 12.0));
                for (int start = 1; start <= d.Pages; start += chunk)
                {
                    int end = Math.Min(d.Pages, start + chunk - 1);
                    book.Units.Add(new BookUnit
                    {
                        Title = $"第 {start}–{end} 页",
                        Detail = "PDF 目录不足，按页数均分；建议在书库里改成章节名",
                        Phase = -1
                    });
                }
            }

            if (book.Units.Count > 1)
                books.Add(book);
        }
        return books;
    }
}
