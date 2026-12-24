using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace XvrAutoLogin;

/// <summary>
/// 透過 GitHub API 檢查最新 Release，有新版就下載並替換目前的 exe。
/// </summary>
internal static class Updater
{
    // ★★★ 改成你的 GitHub 帳號與存放庫名稱 ★★★
    private const string Owner = "qiutanglian";
    private const string Repo = "XvrAutoLogin";

    /// <summary>更新後重新啟動時帶的參數</summary>
    public const string UpdatedArg = "--updated";

    public sealed record UpdateInfo(Version Version, string Tag, string AssetName, string DownloadUrl,
                                    long Size, string Sha256, string PageUrl);

    /// <summary>不能自動更新的原因；null 代表可以更新</summary>
    public static string DisabledReason
    {
        get
        {
#if DEBUG
            return "Debug 模式不檢查更新";
#else
            return Owner == "your-github-account" ? "尚未設定 GitHub 帳號（Updater.cs 的 Owner）" : null;
#endif
        }
    }

    public static Version CurrentVersion =>
        Normalize(Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(0, 0));

    /// <summary>顯示用版本字串，例如 1.0、1.2.3</summary>
    public static string DisplayVersion(Version v) => v.Build > 0 ? v.ToString(3) : v.ToString(2);

    private static Version Normalize(Version v) =>
        new(v.Major, v.Minor, Math.Max(v.Build, 0), Math.Max(v.Revision, 0));

    private static HttpClient CreateClient(TimeSpan timeout)
    {
        var http = new HttpClient { Timeout = timeout };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("XvrAutoLogin-Updater");   // GitHub API 必須有 User-Agent
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return http;
    }

    /// <summary>查詢最新 Release；沒有新版本時回傳 null</summary>
    public static async Task<UpdateInfo> CheckAsync()
    {
        using var http = CreateClient(TimeSpan.FromSeconds(10));
        using var resp = await http.GetAsync($"https://api.github.com/repos/{Owner}/{Repo}/releases/latest");
        if (resp.StatusCode == System.Net.HttpStatusCode.NotFound)
            throw new InvalidOperationException($"找不到 {Owner}/{Repo} 的 Release（帳號/存放庫名稱錯誤，或存放庫不是公開的）");
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"GitHub 回應 {(int)resp.StatusCode} {resp.ReasonPhrase}");

        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        var root = doc.RootElement;

        string tag = root.GetProperty("tag_name").GetString() ?? "";
        if (!Version.TryParse(tag.TrimStart('v', 'V'), out var latest))
            throw new InvalidOperationException($"無法解析版本號：{tag}");

        latest = Normalize(latest);
        if (latest <= CurrentVersion) return null;

        foreach (var asset in root.GetProperty("assets").EnumerateArray())
        {
            string name = asset.GetProperty("name").GetString() ?? "";
            if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;

            // GitHub 會提供 "digest": "sha256:xxxx"，有的話用來驗證下載內容
            string sha256 = null;
            if (asset.TryGetProperty("digest", out var digest) && digest.ValueKind == JsonValueKind.String)
            {
                string d = digest.GetString() ?? "";
                if (d.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) sha256 = d[7..];
            }

            return new UpdateInfo(
                latest, tag, name,
                asset.GetProperty("browser_download_url").GetString(),
                asset.GetProperty("size").GetInt64(),
                sha256,
                root.GetProperty("html_url").GetString());
        }
        throw new InvalidOperationException($"{tag} 的 Release 裡沒有 exe 檔");
    }

    /// <summary>目前設定的更新來源，顯示用</summary>
    public static string Source => $"{Owner}/{Repo}";

    /// <summary>
    /// 下載新版、驗證後替換目前的 exe。
    /// 新檔使用 Release 上的檔名（例如 XvrAutoLogin_v1.1.exe），舊檔改名為 .old，待新版啟動後刪除。
    /// 回傳新版 exe 的路徑與舊檔路徑。
    /// </summary>
    public static async Task<(string NewExe, string OldFile)> DownloadAndInstallAsync(UpdateInfo info, IProgress<int> progress)
    {
        string exePath = Environment.ProcessPath!;
        string dir = Path.GetDirectoryName(exePath)!;
        string targetPath = Path.Combine(dir, Path.GetFileName(info.AssetName));  // 新版檔名
        string newPath = targetPath + ".new";
        string oldPath = exePath + ".old";

        // 1. 下載到 .new
        using (var http = CreateClient(TimeSpan.FromMinutes(10)))
        using (var resp = await http.GetAsync(info.DownloadUrl, HttpCompletionOption.ResponseHeadersRead))
        {
            resp.EnsureSuccessStatusCode();
            long total = resp.Content.Headers.ContentLength ?? info.Size;

            await using var src = await resp.Content.ReadAsStreamAsync();
            await using var dst = File.Create(newPath);
            var buffer = new byte[81920];
            long read = 0;
            int n;
            while ((n = await src.ReadAsync(buffer)) > 0)
            {
                await dst.WriteAsync(buffer.AsMemory(0, n));
                read += n;
                if (total > 0) progress?.Report((int)(read * 100 / total));
            }
        }

        // 2. 驗證大小與 SHA-256
        if (info.Size > 0 && new FileInfo(newPath).Length != info.Size)
        {
            File.Delete(newPath);
            throw new IOException("下載的檔案大小不符，已取消更新。");
        }
        if (info.Sha256 != null)
        {
            string hash;
            using (var fs = File.OpenRead(newPath))
                hash = Convert.ToHexString(SHA256.HashData(fs));

            if (!hash.Equals(info.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(newPath);
                throw new IOException("下載的檔案驗證失敗（SHA-256 不符），已取消更新。");
            }
        }

        // 3. 執行中的 exe 不能覆蓋但可以改名：目前 → .old，.new → 新版檔名
        if (File.Exists(oldPath)) File.Delete(oldPath);
        File.Move(exePath, oldPath);
        try
        {
            File.Move(newPath, targetPath, overwrite: true);
        }
        catch
        {
            File.Move(oldPath, exePath);   // 失敗就還原
            throw;
        }

        return (targetPath, oldPath);
    }

    /// <summary>啟動新版，並告訴它舊檔的位置以便刪除（本程式隨後自行結束）</summary>
    public static void Restart(string newExe, string oldFile)
    {
        var psi = new ProcessStartInfo(newExe) { UseShellExecute = false };
        psi.ArgumentList.Add(UpdatedArg);
        psi.ArgumentList.Add(oldFile);
        Process.Start(psi);
    }

    /// <summary>刪除更新後留下的舊版檔案（舊程式可能還在結束中，所以重試幾次）</summary>
    public static void CleanupOldVersion(string oldFile)
    {
        string exePath = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exePath)) return;

        try { File.Delete(exePath + ".new"); } catch { }

        // 要刪的檔案：參數指定的舊檔、自己的 .old、同資料夾內所有 XvrAutoLogin*.old 殘留
        var targets = new List<string> { oldFile, exePath + ".old" };
        try
        {
            targets.AddRange(Directory.GetFiles(Path.GetDirectoryName(exePath)!, "XvrAutoLogin*.old"));
        }
        catch { }

        // 只刪 .old 結尾的檔案，避免誤刪
        foreach (string path in targets.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (string.IsNullOrEmpty(path) || !path.EndsWith(".old", StringComparison.OrdinalIgnoreCase))
                continue;

            for (int i = 0; i < 20 && File.Exists(path); i++)
            {
                try { File.Delete(path); }
                catch { Thread.Sleep(500); }
            }
        }
    }
}
