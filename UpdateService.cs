using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;

namespace QiuZhenPlanner;

public sealed class UpdateInfo
{
    public Version Version { get; set; }
    public string Tag { get; set; } = "";
    public string Notes { get; set; } = "";
    public string AssetUrl { get; set; } = "";
    public string HtmlUrl { get; set; } = "";
}

public static class UpdateService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    static UpdateService()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("StudyAssistant-Updater");
        Http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    public static Version CurrentVersion =>
        Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0);

    public static async Task<UpdateInfo> CheckAsync(string owner, string repo)
    {
        if (string.IsNullOrWhiteSpace(owner) || string.IsNullOrWhiteSpace(repo))
            throw new InvalidOperationException("还没有填写 GitHub 仓库（owner/repo）。");

        string url = $"https://api.github.com/repos/{owner.Trim()}/{repo.Trim()}/releases/latest";
        using var resp = await Http.GetAsync(url).ConfigureAwait(false);
        string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"GitHub 返回 HTTP {(int)resp.StatusCode}：{Shorten(body)}");

        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        string tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
        string notes = root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
        string html = root.TryGetProperty("html_url", out var h) ? h.GetString() ?? "" : "";
        string asset = "";
        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var a in assets.EnumerateArray())
            {
                string name = a.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                string dl = a.TryGetProperty("browser_download_url", out var d) ? d.GetString() ?? "" : "";
                if (dl.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                    (asset.Length == 0 || name.Contains("学习助手") || name.Contains("StudyAssistant")))
                    asset = dl;
            }
        }

        string cleaned = tag.TrimStart('v', 'V');
        if (!Version.TryParse(cleaned, out var version))
            version = new Version(0, 0, 0);

        return new UpdateInfo { Version = version, Tag = tag, Notes = notes, AssetUrl = asset, HtmlUrl = html };
    }

    public static async Task<string> DownloadAsync(string assetUrl)
    {
        if (string.IsNullOrWhiteSpace(assetUrl))
            throw new InvalidOperationException("这个 release 没有 exe 附件。");

        string dir = Path.Combine(Path.GetTempPath(), "StudyAssistantUpdate");
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, "学习助手-new.exe");
        byte[] bytes = await Http.GetByteArrayAsync(assetUrl).ConfigureAwait(false);
        File.WriteAllBytes(file, bytes);
        return file;
    }

    public static void ApplyAndRestart(string newExe)
    {
        string current = Environment.ProcessPath;
        if (string.IsNullOrEmpty(current))
            throw new InvalidOperationException("找不到当前 exe 路径。");

        string dir = Path.GetDirectoryName(current) ?? AppContext.BaseDirectory;
        string script = Path.Combine(Path.GetTempPath(), "StudyAssistantUpdate", "apply-update.cmd");
        Directory.CreateDirectory(Path.GetDirectoryName(script)!);

        string content =
            "@echo off\r\n" +
            "chcp 65001 >nul\r\n" +
            "timeout /t 2 /nobreak >nul\r\n" +
            "taskkill /f /im \"" + Path.GetFileName(current) + "\" >nul 2>&1\r\n" +
            "move /y \"" + newExe + "\" \"" + current + "\" >nul\r\n" +
            "start \"\" \"" + current + "\"\r\n" +
            "del \"%~f0\"\r\n";
        File.WriteAllText(script, content);

        Process.Start(new ProcessStartInfo("cmd.exe", "/c \"" + script + "\"")
        {
            CreateNoWindow = true,
            UseShellExecute = false
        });
        System.Windows.Application.Current.Shutdown();
    }

    private static string Shorten(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        s = s.Replace("\r", "").Replace("\n", " ");
        return s.Length > 200 ? s[..200] : s;
    }
}
