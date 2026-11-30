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

    public static void CleanupOldVersions()
    {
        try
        {
            string current = Environment.ProcessPath ?? "";
            string dir = Path.GetDirectoryName(current) ?? "";
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;

            foreach (string file in Directory.GetFiles(dir))
            {
                if (string.Equals(file, current, StringComparison.OrdinalIgnoreCase)) continue;
                string name = Path.GetFileName(file);
                bool old = name.StartsWith("旧版本-", StringComparison.OrdinalIgnoreCase)
                           || name.Contains(".old-", StringComparison.OrdinalIgnoreCase)
                           || name.Equals("学习助手-update.exe", StringComparison.OrdinalIgnoreCase);
                if (!old) continue;
                try { File.Delete(file); } catch { }
            }
        }
        catch
        {
        }
    }

    public static void ApplyAndRestart(string newExe)
    {
        string current = Environment.ProcessPath;
        if (string.IsNullOrEmpty(current) || !File.Exists(current))
            throw new InvalidOperationException("找不到当前 exe 路径。");

        string dir = Path.GetDirectoryName(current) ?? AppContext.BaseDirectory;
        string staged = Path.Combine(dir, "学习助手-update.exe");
        File.Copy(newExe, staged, true);

        string work = Path.Combine(Path.GetTempPath(), "StudyAssistantUpdate");
        Directory.CreateDirectory(work);
        string script = Path.Combine(work, "apply-update.ps1");
        string log = Path.Combine(dir, "update.log");

        string content = """
param(
  [int]$TargetPid,
  [string]$Current,
  [string]$Staged,
  [string]$Log
)
function Write-Log([string]$m) {
  try { Add-Content -LiteralPath $Log -Value ("{0} {1}" -f (Get-Date -Format "yyyy-MM-dd HH:mm:ss"), $m) } catch {}
}
Write-Log "helper start pid=$TargetPid current=$Current staged=$Staged"

$deadline = (Get-Date).AddSeconds(40)
while ((Get-Process -Id $TargetPid -ErrorAction SilentlyContinue) -and ((Get-Date) -lt $deadline)) {
  Start-Sleep -Milliseconds 400
}

for ($i = 0; $i -lt 60; $i++) {
  try {
    if (Test-Path -LiteralPath $Current) {
      $backup = "$Current.old-" + (Get-Date -Format "yyyyMMddHHmmss")
      Move-Item -LiteralPath $Current -Destination $backup -Force -ErrorAction Stop
    }
    Move-Item -LiteralPath $Staged -Destination $Current -Force -ErrorAction Stop
    Write-Log "replaced OK"
    Start-Process -FilePath $Current

    $dir = Split-Path -Parent $Current
    for ($j = 0; $j -lt 10; $j++) {
      $left = @(Get-ChildItem -LiteralPath $dir -File -ErrorAction SilentlyContinue | Where-Object {
        $_.FullName -ne $Current -and ($_.Name -like "旧版本-*.exe" -or $_.Name -like "*.old-*" -or $_.Name -eq "学习助手-update.exe")
      })
      if ($left.Count -eq 0) { break }
      foreach ($f in $left) {
        try { Remove-Item -LiteralPath $f.FullName -Force -ErrorAction Stop } catch {}
      }
      Start-Sleep -Milliseconds 300
    }
    Write-Log "cleanup old done"
    exit 0
  } catch {
    Write-Log ("retry {0}: {1}" -f $i, $_.Exception.Message)
    Start-Sleep -Milliseconds 500
  }
}

Write-Log "replace FAILED, restart old"
Start-Process -FilePath $Current
exit 1
""";
        File.WriteAllText(script, content, new System.Text.UTF8Encoding(true));

        int pid = Environment.ProcessId;
        var psi = new ProcessStartInfo("powershell.exe",
            "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + script +
            "\" -TargetPid " + pid + " -Current \"" + current + "\" -Staged \"" + staged + "\" -Log \"" + log + "\"")
        {
            CreateNoWindow = true,
            UseShellExecute = false
        };
        Process.Start(psi);
        System.Windows.Application.Current.Shutdown();
    }

    private static string Shorten(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        s = s.Replace("\r", "").Replace("\n", " ");
        return s.Length > 200 ? s[..200] : s;
    }
}
